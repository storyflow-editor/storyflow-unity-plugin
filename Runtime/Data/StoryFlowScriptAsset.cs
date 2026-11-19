using System;
using System.Collections.Generic;
using UnityEngine;

namespace StoryFlow.Data
{
    public class StoryFlowScriptAsset : ScriptableObject
    {
        public string ScriptPath;
        public string StartNodeId = "0";

        /// <summary>
        /// SHA-256 of the condensed source JSON this asset was last built from, together
        /// with the media it actually ended up resolving. The importer skips rewriting this
        /// asset while the value still matches, and writes it only after the save reached
        /// disk — a failed save clears it, so the next sync retries instead of skipping
        /// forever. Bookkeeping, not authoring data: hidden from the inspector, but
        /// serialized, because it is worthless if it does not survive a domain reload.
        /// </summary>
        [HideInInspector] public string ImportedSourceHash;

        // Set by a sync, never in the inspector: see RemovedFromStoryFlowEditor and LiveScriptPath.
        [SerializeField, HideInInspector] private bool removedFromStoryFlowEditor;
        [SerializeField, HideInInspector] private string liveScriptPath;

        [SerializeField] private List<SerializedNode> serializedNodes = new();
        [SerializeField] private List<StoryFlowConnection> connections = new();
        [SerializeField] private List<SerializedVariable> serializedVariables = new();
        [SerializeField] private List<SerializedString> serializedStrings = new();
        [SerializeField] private List<SerializedAsset> serializedAssets = new();
        [SerializeField] private List<StoryFlowFlowDef> flows = new();

        // Runtime dictionaries (built from serialized lists)
        [NonSerialized] private Dictionary<string, StoryFlowNode> _nodes;
        [NonSerialized] private Dictionary<string, StoryFlowVariable> _variables;
        [NonSerialized] private Dictionary<string, string> _strings;
        [NonSerialized] private Dictionary<string, StoryFlowAsset> _assets;

        // Connection indices
        [NonSerialized] private Dictionary<string, StoryFlowConnection> _sourceHandleIndex;
        [NonSerialized] private Dictionary<string, List<StoryFlowConnection>> _sourceNodeIndex;
        [NonSerialized] private Dictionary<string, List<StoryFlowConnection>> _targetNodeIndex;
        [NonSerialized] private bool _indicesBuilt;

        // Resolved asset references (asset key → Unity object)
        [SerializeField] public List<ResolvedAssetEntry> ResolvedAssetEntries = new();
        [NonSerialized] private Dictionary<string, UnityEngine.Object> _resolvedAssets;

        #region Serialization Helpers

        [Serializable]
        public class ResolvedAssetEntry
        {
            public string Key;
            public UnityEngine.Object Asset;
        }

        [Serializable]
        public class SerializedNode
        {
            public string Id;
            public StoryFlowNodeType Type;

            /// <summary>
            /// The original type string from the JSON export (e.g. "setBool"). Carried through
            /// to StoryFlowNode.RawType so unknown-node logs name the real type and string-keyed
            /// custom handlers can dispatch on it.
            /// </summary>
            public string RawType;

            public List<SerializedKV> Data = new();
        }

        [Serializable]
        public class SerializedKV
        {
            public string Key;
            public string Value;
        }

        [Serializable]
        public class SerializedVariable
        {
            public string Id;
            public string Name;
            public StoryFlowVariableType Type;
            public string DefaultValueJson;
            public bool IsArray;
            public List<string> EnumValues = new();
            public bool IsInput;
            public bool IsOutput;

            // Map variables only (Type == StoryFlowVariableType.Map)
            public StoryFlowVariableType KeyType;
            public StoryFlowVariableType ValueType;
            public List<string> KeyEnumValues = new();
            public List<string> ValueEnumValues = new();
        }

        [Serializable]
        public class SerializedString
        {
            public string Key;
            public string Value;
        }

        [Serializable]
        public class SerializedAsset
        {
            public string Id;
            public string Path;
            public string Type;
        }

        #endregion

        #region Public Properties

        public List<StoryFlowConnection> Connections => connections;
        public List<StoryFlowFlowDef> Flows => flows;

        /// <summary>
        /// True for a script asset a sync or Clean Up Leftovers kept, mostly because something in the project still
        /// uses it, though StoryFlow Editor no longer has its script here: the script was deleted there, or the asset
        /// is an older copy of a script that is now elsewhere (<see cref="LiveScriptPath"/>). Its content is out of
        /// date, so starting it refuses instead of playing it. The import that writes a script into the asset again,
        /// restored in StoryFlow Editor or carried on there, clears it.
        /// </summary>
        public bool RemovedFromStoryFlowEditor => removedFromStoryFlowEditor;

        /// <summary>
        /// For a script asset marked <see cref="RemovedFromStoryFlowEditor"/> that is an older copy of a script
        /// StoryFlow Editor still has, that script's path now, the key GetScriptByPath looks up ("act1/intro.json").
        /// Empty for a script deleted in StoryFlow Editor, and for an asset not marked.
        /// </summary>
        public string LiveScriptPath => liveScriptPath;

        public Dictionary<string, StoryFlowNode> Nodes
        {
            get
            {
                if (_nodes == null) RebuildRuntimeData();
                return _nodes;
            }
        }

        public Dictionary<string, StoryFlowVariable> Variables
        {
            get
            {
                if (_variables == null) RebuildRuntimeData();
                return _variables;
            }
        }

        public Dictionary<string, string> Strings
        {
            get
            {
                if (_strings == null) RebuildRuntimeData();
                return _strings;
            }
        }

        public Dictionary<string, StoryFlowAsset> Assets
        {
            get
            {
                if (_assets == null) RebuildRuntimeData();
                return _assets;
            }
        }

        public Dictionary<string, UnityEngine.Object> ResolvedAssets
        {
            get
            {
                if (_resolvedAssets == null) RebuildResolvedAssets();
                return _resolvedAssets;
            }
        }

        #endregion

        #region Initialization

        private void OnEnable()
        {
            _indicesBuilt = false;
            _nodes = null;
            _resolvedAssets = null;
        }

        private void RebuildRuntimeData()
        {
            _nodes = new Dictionary<string, StoryFlowNode>(serializedNodes.Count);
            foreach (var sn in serializedNodes)
            {
                var node = new StoryFlowNode { Id = sn.Id, Type = sn.Type, RawType = sn.RawType };
                foreach (var kv in sn.Data)
                    node.Data[kv.Key] = kv.Value;
                _nodes[sn.Id] = node;
            }

            _variables = new Dictionary<string, StoryFlowVariable>(serializedVariables.Count);
            foreach (var sv in serializedVariables)
            {
                var variable = new StoryFlowVariable
                {
                    Id = sv.Id,
                    Name = sv.Name,
                    Type = sv.Type,
                    IsArray = sv.IsArray,
                    EnumValues = sv.EnumValues != null ? new List<string>(sv.EnumValues) : new List<string>(),
                    IsInput = sv.IsInput,
                    IsOutput = sv.IsOutput,
                    KeyType = sv.KeyType,
                    ValueType = sv.ValueType,
                    KeyEnumValues = sv.KeyEnumValues != null ? new List<string>(sv.KeyEnumValues) : new List<string>(),
                    ValueEnumValues = sv.ValueEnumValues != null ? new List<string>(sv.ValueEnumValues) : new List<string>(),
                    Value = sv.Type == StoryFlowVariableType.Map
                        ? StoryFlowVariant.DeserializeMapFromJson(sv.KeyType, sv.ValueType, sv.DefaultValueJson)
                        : sv.IsArray
                            ? StoryFlowVariant.DeserializeArrayFromJson(sv.Type, sv.DefaultValueJson)
                            : DeserializeVariant(sv.Type, sv.DefaultValueJson)
                };
                _variables[sv.Id] = variable;
            }

            _strings = new Dictionary<string, string>(serializedStrings.Count);
            foreach (var ss in serializedStrings)
                _strings[ss.Key] = ss.Value;

            _assets = new Dictionary<string, StoryFlowAsset>(serializedAssets.Count);
            foreach (var sa in serializedAssets)
                _assets[sa.Id] = new StoryFlowAsset { Id = sa.Id, Path = sa.Path, Type = sa.Type };
        }

        public void BuildIndices()
        {
            if (_indicesBuilt) return;

            _sourceHandleIndex = new Dictionary<string, StoryFlowConnection>(connections.Count);
            _sourceNodeIndex = new Dictionary<string, List<StoryFlowConnection>>();
            _targetNodeIndex = new Dictionary<string, List<StoryFlowConnection>>();

            foreach (var conn in connections)
            {
                if (!string.IsNullOrEmpty(conn.SourceHandle))
                    _sourceHandleIndex[conn.SourceHandle] = conn;

                if (!_sourceNodeIndex.TryGetValue(conn.Source, out var sourceList))
                {
                    sourceList = new List<StoryFlowConnection>();
                    _sourceNodeIndex[conn.Source] = sourceList;
                }
                sourceList.Add(conn);

                if (!_targetNodeIndex.TryGetValue(conn.Target, out var targetList))
                {
                    targetList = new List<StoryFlowConnection>();
                    _targetNodeIndex[conn.Target] = targetList;
                }
                targetList.Add(conn);
            }

            _indicesBuilt = true;
        }

        private void RebuildResolvedAssets()
        {
            _resolvedAssets = new Dictionary<string, UnityEngine.Object>(ResolvedAssetEntries.Count);
            foreach (var entry in ResolvedAssetEntries)
            {
                if (entry.Asset != null)
                    _resolvedAssets[entry.Key] = entry.Asset;
            }
        }

        #endregion

        #region Lookup Methods

        public StoryFlowNode GetNode(string id)
        {
            return Nodes.TryGetValue(id, out var node) ? node : null;
        }

        public string GetString(string key)
        {
            return Strings.TryGetValue(key, out var value) ? value : null;
        }

        public StoryFlowVariable GetVariable(string id)
        {
            return Variables.TryGetValue(id, out var variable) ? variable : null;
        }

        public StoryFlowConnection FindEdgeBySourceHandle(string sourceHandle)
        {
            BuildIndices();
            return _sourceHandleIndex.TryGetValue(sourceHandle, out var conn) ? conn : null;
        }

        public List<StoryFlowConnection> GetEdgesFromSource(string nodeId)
        {
            BuildIndices();
            return _sourceNodeIndex.TryGetValue(nodeId, out var list) ? list : new List<StoryFlowConnection>();
        }

        public List<StoryFlowConnection> GetEdgesByTarget(string nodeId)
        {
            BuildIndices();
            return _targetNodeIndex.TryGetValue(nodeId, out var list) ? list : new List<StoryFlowConnection>();
        }

        public StoryFlowConnection FindInputEdge(string nodeId, string targetHandleSuffix)
        {
            BuildIndices();
            var targetHandle = StoryFlowHandles.Target(nodeId, targetHandleSuffix);
            if (_targetNodeIndex.TryGetValue(nodeId, out var edges))
            {
                // Try exact match first
                foreach (var edge in edges)
                {
                    if (edge.TargetHandle == targetHandle)
                        return edge;
                }

                // Fallback: prefix match for handles with a single trailing token (no further
                // hyphen). The editor appends a single suffix segment to handles — usually a
                // numeric option ID like "string-2" / "string-array-1", but sometimes a literal
                // keyword like "string-array-array" (forEach array input) or "boolean-condition"
                // (Branch). The runtime constants omit it (e.g., "string", "string-array"), so we
                // accept any one-token suffix. Rejecting anything with an internal hyphen prevents
                // the suffix "string" from incorrectly matching "string-array-1" / "string-array-array"
                // (the array-input handles), or "string-array" from matching "string-array-param-XXX"
                // (the runScript-param handles, which are resolved via exact match instead).
                // The token may be empty: a pin with no option ID is exported as "string-" (the
                // input of every conversion, Not and the single-input string ops).
                var prefix = targetHandle + "-";
                foreach (var edge in edges)
                {
                    if (edge.TargetHandle == null || !edge.TargetHandle.StartsWith(prefix)) continue;
                    var rest = edge.TargetHandle.Substring(prefix.Length);
                    if (rest.IndexOf('-') >= 0) continue;
                    return edge;
                }
            }
            return null;
        }

        #endregion

        #region Setters (Used by Importer)

        /// <summary>
        /// Replaces the serialized data and invalidates the [NonSerialized] cache built over
        /// it, for the reason ClearResolvedAssets below spells out: those caches are built
        /// lazily and otherwise reset only by OnEnable, which a re-import inside one editor
        /// session never gets. Replacing the list alone leaves every lookup serving the
        /// previous import's data for the rest of the session.
        ///
        /// SetFlows needs no counterpart — Flows hands out the serialized list itself.
        /// </summary>
        public void SetNodes(List<SerializedNode> nodes)
        {
            serializedNodes = nodes;
            _nodes = null;
        }

        public void SetConnections(List<StoryFlowConnection> conns)
        {
            connections = conns;
            // The three connection indices are rebuilt as a set, so the flag is the whole
            // invalidation — the same one OnEnable performs.
            _indicesBuilt = false;
        }

        public void SetVariables(List<SerializedVariable> vars)
        {
            serializedVariables = vars;
            _variables = null;
        }

        public void SetStrings(List<SerializedString> strings)
        {
            serializedStrings = strings;
            _strings = null;
        }

        public void SetAssets(List<SerializedAsset> assets)
        {
            serializedAssets = assets;
            _assets = null;
        }

        public void SetFlows(List<StoryFlowFlowDef> flowDefs) => flows = flowDefs;

        /// <summary>
        /// Sets or clears <see cref="RemovedFromStoryFlowEditor"/>, with the path the script of a marked older copy has
        /// now (<see cref="LiveScriptPath"/>), none for a deleted script. Clearing the mark clears the path.
        /// </summary>
        public void SetRemovedFromStoryFlowEditor(bool removed, string livePath = null)
        {
            removedFromStoryFlowEditor = removed;
            liveScriptPath = removed && !string.IsNullOrEmpty(livePath) ? livePath : null;
        }

        /// <summary>
        /// Drops every cache built over the serialized data, so the next read builds it again from that data. For the
        /// editor's Clean Up Leftovers, which gives an older copy of a script the current one's serialized data whole
        /// (EditorUtility.CopySerialized), past the setters above, and no OnEnable follows to drop the old caches.
        /// </summary>
        public void InvalidateRuntimeData()
        {
            _nodes = null;
            _variables = null;
            _strings = null;
            _assets = null;
            _indicesBuilt = false;
            _resolvedAssets = null;
        }

        /// <summary>
        /// Empties the resolved-asset pool and invalidates the runtime cache. Used by the
        /// importer to rebuild the pool from scratch each import. Clearing the serialized list
        /// alone would leave the [NonSerialized] cache stale until the next OnEnable.
        /// </summary>
        public void ClearResolvedAssets()
        {
            ResolvedAssetEntries.Clear();
            _resolvedAssets = null;
        }

        public void SetResolvedAsset(string key, UnityEngine.Object asset)
        {
            for (int i = 0; i < ResolvedAssetEntries.Count; i++)
            {
                if (ResolvedAssetEntries[i].Key == key)
                {
                    ResolvedAssetEntries[i].Asset = asset;
                    _resolvedAssets = null;
                    return;
                }
            }
            ResolvedAssetEntries.Add(new ResolvedAssetEntry { Key = key, Asset = asset });
            _resolvedAssets = null;
        }

        #endregion

        #region Helpers

        private static StoryFlowVariant DeserializeVariant(StoryFlowVariableType type, string json)
        {
            return StoryFlowVariant.DeserializeFromJson(type, json);
        }

        #endregion
    }
}
