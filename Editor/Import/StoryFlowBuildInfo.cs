using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoryFlow.Utilities;

namespace StoryFlow.Editor
{
    /// <summary>
    /// What a build says about itself, the input every Live Sync reconcile starts from: project.json's project id,
    /// export time, data-only flag and contents list, with the character ids of character-index.json and the Data
    /// Asset ids of data-assets.json.
    ///
    /// A build from an older StoryFlow Editor lists no contents. It reads with HasContents false, whatever else is in
    /// it or missing, and reading it never throws: nothing reconciles from it, so it is read no further than
    /// project.json. A build that lists its contents is read whole or not at all, because a reconcile that saw half a
    /// build would take the other half for deleted. Read throws InvalidDataException naming the file when its contents
    /// list or skipped sources can't be read, or when character-index.json or data-assets.json, which every export that
    /// lists its contents writes, is missing or can't be read.
    ///
    /// What is read is kept as written, and judging it is the reconcile's: a listed script with no id or a malformed
    /// one, two scripts with one id and a path outside the build each stop it in the planner, and a source the export
    /// skipped stops it in StoryFlowReconcile. The two sidecars are read by the importer's own rules: an entry the
    /// importer skips is skipped here.
    /// </summary>
    public sealed class StoryFlowBuildInfo
    {
        /// <summary>project.json's projectId: null when the project has none.</summary>
        public string ProjectId;

        /// <summary>
        /// project.json's metadata.modified, the export time, exactly as written: null when it has none.
        /// </summary>
        public string Modified;

        /// <summary>True when the export copied no media (a data-only sync).</summary>
        public bool DataOnly;

        /// <summary>
        /// True when project.json lists its contents; false for a build from an older StoryFlow Editor.
        /// </summary>
        public bool HasContents;

        /// <summary>
        /// contents.scripts in the build's order. Each path as written, which is the key GetScriptByPath looks up
        /// ("scripts/main.json"), with its id as written: null when the entry has none.
        /// </summary>
        public List<(string Path, string Id)> Scripts = new List<(string Path, string Id)>();

        /// <summary>contents.media: every media path the build references, copied or not, as written.</summary>
        public List<string> Media = new List<string>();

        /// <summary>
        /// character-index.json: each character's da_ id to its record key, as the importer stores the key (lowercase,
        /// forward slashes: a key of StoryFlowProjectAsset.Characters).
        /// </summary>
        public Dictionary<string, string> CharacterIdToKey = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The ids of data-assets.json's dataAssets the importer makes an asset for.</summary>
        public HashSet<string> DataAssetIds = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// project.json's skippedSources: each source of the project the export could not read and so left out, its
        /// project-relative path as StoryFlow Editor names it. Empty when it skipped nothing.
        /// </summary>
        public List<string> SkippedSources = new List<string>();

        /// <summary>Reads the build in the folder buildDir. See the class summary for what throws.</summary>
        public static StoryFlowBuildInfo Read(string buildDir)
        {
            var info = new StoryFlowBuildInfo();
            string projectPath = Path.Combine(buildDir, "project.json");

            JObject project;
            try
            {
                project = Load(projectPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                // A project.json that can't be read lists no contents either, so the build reads as old. The import
                // reports what is wrong with it.
                return info;
            }

            info.ProjectId = StringOrNull(project["projectId"]);
            info.Modified = StringOrNull((project["metadata"] as JObject)?["modified"]);
            info.DataOnly = project["dataOnly"]?.Type == JTokenType.Boolean && (bool)project["dataOnly"];

            JToken contents = project["contents"];
            if (contents == null)
                return info;

            info.HasContents = true;
            ReadContents(contents, info);
            ReadSkippedSources(project["skippedSources"], info);
            ReadCharacterIndex(Path.Combine(buildDir, "character-index.json"), info);
            ReadDataAssets(Path.Combine(buildDir, "data-assets.json"), info);
            return info;
        }

        /// <summary>
        /// project.json's skippedSources, which the export writes only when it skipped a source it could not read: none
        /// skipped when it is absent or null.
        /// </summary>
        private static void ReadSkippedSources(JToken skipped, StoryFlowBuildInfo info)
        {
            if (skipped == null || skipped.Type == JTokenType.Null) return;
            if (!(skipped is JArray sources))
                throw new InvalidDataException(
                    "The build's project.json lists its skipped sources in a shape this plugin can't read.");
            foreach (JToken source in sources)
            {
                string path = StringOrNull(source);
                if (string.IsNullOrEmpty(path))
                {
                    throw new InvalidDataException(
                        "The build's project.json lists a skipped source that is not a path.");
                }
                info.SkippedSources.Add(path);
            }
        }

        private static void ReadContents(JToken contents, StoryFlowBuildInfo info)
        {
            var lists = contents as JObject;
            if (!(lists?["scripts"] is JArray scripts) || !(lists["media"] is JArray media))
                throw new InvalidDataException(
                    "The build's project.json lists its contents in a shape this plugin can't read.");

            foreach (JToken script in scripts)
            {
                string path = StringOrNull((script as JObject)?["path"]);
                if (string.IsNullOrEmpty(path))
                    throw new InvalidDataException("The build's project.json lists a script with no path.");
                info.Scripts.Add((path, StringOrNull(script["id"])));
            }

            foreach (JToken entry in media)
            {
                string path = StringOrNull(entry);
                if (string.IsNullOrEmpty(path))
                    throw new InvalidDataException("The build's project.json lists a media entry that is not a path.");
                info.Media.Add(path);
            }
        }

        /// <summary>character-index.json as the importer reads it into the character id bridge.</summary>
        private static void ReadCharacterIndex(string path, StoryFlowBuildInfo info)
        {
            JObject index = LoadSidecar(path, "character-index.json");

            // Read as text, as the importer reads it, so a number 1 is version 1 too.
            if ((index["schemaVersion"] as JValue)?.ToString(CultureInfo.InvariantCulture) != "1")
                throw new InvalidDataException(
                    "The build's character-index.json is not in the version this plugin reads (schemaVersion 1).");
            if (!(index["characters"] is JObject characters))
                throw new InvalidDataException("The build's character-index.json has no characters object.");

            foreach (JProperty character in characters.Properties())
            {
                if (character.Value.Type != JTokenType.String) continue;
                string key = StoryFlowPathNormalizer.NormalizeCharacterPath((string)character.Value);
                if (key.Length == 0) continue;
                info.CharacterIdToKey[character.Name] = key;
            }
        }

        /// <summary>data-assets.json as the importer reads it: one asset for each entry that is an object.</summary>
        private static void ReadDataAssets(string path, StoryFlowBuildInfo info)
        {
            JObject seed = LoadSidecar(path, "data-assets.json");

            if (!(seed["dataAssets"] is JObject dataAssets))
                throw new InvalidDataException("The build's data-assets.json has no dataAssets object.");

            foreach (JProperty dataAsset in dataAssets.Properties())
            {
                if (dataAsset.Value is JObject) info.DataAssetIds.Add(dataAsset.Name);
            }
        }

        /// <summary>
        /// A build file as a JSON object, with every string kept as written: by default the JSON reader turns a string
        /// that looks like a date, such as metadata.modified, into a DateTime that no longer reads back the same.
        /// </summary>
        private static JObject Load(string path)
        {
            using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(path))))
            {
                reader.DateParseHandling = DateParseHandling.None;
                JObject json = JObject.Load(reader);
                // As JObject.Parse does: anything after the object but a comment throws.
                while (reader.Read()) { }
                return json;
            }
        }

        /// <summary>
        /// A sidecar every export that lists its contents writes before project.json, so one that is missing makes the
        /// build incomplete: read as empty, it would take every character or Data Asset for deleted.
        /// </summary>
        private static JObject LoadSidecar(string path, string file)
        {
            if (!File.Exists(path))
            {
                throw new InvalidDataException($"The build is incomplete: {file} is missing. Sync again once " +
                                               "StoryFlow Editor has finished exporting.");
            }
            try
            {
                return Load(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                throw new InvalidDataException($"The build's {file} can't be read: {e.Message}");
            }
        }

        private static string StringOrNull(JToken token)
        {
            return token != null && token.Type == JTokenType.String ? (string)token : null;
        }
    }
}
