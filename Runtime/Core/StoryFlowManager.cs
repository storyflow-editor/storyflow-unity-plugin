using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using StoryFlow.Execution;
using StoryFlow.Utilities;
using UnityEngine;

namespace StoryFlow
{
    /// <summary>
    /// Singleton manager that holds shared state across all StoryFlowComponent instances.
    /// Auto-creates itself at runtime and auto-discovers the project asset.
    /// Persists across scene loads via DontDestroyOnLoad.
    /// </summary>
    [AddComponentMenu("StoryFlow/StoryFlow Manager")]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public partial class StoryFlowManager : MonoBehaviour
    {
        public static StoryFlowManager Instance { get; private set; }

        [Header("Project")]
        [Tooltip("The StoryFlow Editor project asset. Auto-discovered if not assigned.")]
        public StoryFlowProjectAsset Project;

        // Shared mutable state (runtime copies)
        [NonSerialized] internal Dictionary<string, StoryFlowVariable> GlobalVariables = new();
        [NonSerialized] internal Dictionary<string, StoryFlowCharacterData> RuntimeCharacters = new();

        // The character id bridge (characters engine contract §3): character file id ->
        // RuntimeCharacters key, from the project's imported character-index.json. Shared by
        // reference with execution contexts the same way RuntimeCharacters is, and refreshed
        // in DeepCopyRuntimeCharacters — exactly where RuntimeCharacters itself is (re)built,
        // and NEVER at save apply: a save carries character STATE, not the project's id
        // mapping. Empty on a pre-P4 import, so every id lookup falls back to paths.
        [NonSerialized] internal Dictionary<string, string> CharacterIdBridge = new();

        [NonSerialized] internal HashSet<string> UsedOnceOnlyOptions = new();

        // The language every StoryFlow string is read in (localization spec §9). "en" before a
        // project is loaded, which is what every pre-localization export's strings are keyed by;
        // InitializeProject then points it at the project's SOURCE language unless the player
        // has already chosen a language the new project also carries. Unlike the tables it
        // selects, this is not project content but the player's CHOICE, so it lives here rather
        // than on the project asset and no mirror of it exists anywhere else.
        [NonSerialized] private string _currentLanguage = "en";
        [NonSerialized] private bool _hasEstablishedLanguage;

        // The .sfd Data Asset store (engine contract §3). The SEED is rebuilt from the
        // project and never written to again; the OVERLAY holds this session's script
        // writes and is what a save persists. Both are handed to execution contexts by
        // reference, the same way GlobalVariables and RuntimeCharacters are.
        [NonSerialized] internal Dictionary<string, StoryFlowDataAssetDef> DataAssetSeed = new();
        [NonSerialized] internal Dictionary<string, Dictionary<string, StoryFlowVariant>> DataAssetOverlay = new();

        // The host API's refusal latch, ONE per game so the manager's surface and every
        // component's share it — the same typo reported from both would otherwise be two lines,
        // and the point of latching is that it is one. Re-armed in BuildDataAssetSeed.
        [NonSerialized] internal readonly StoryFlowDataAssetAccess.RefusalLatch DataAssetRefusals = new();

        // Dialogue tracking
        private int _activeDialogueCount;

        // =====================================================================
        // Auto-Creation
        // =====================================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoCreate()
        {
            if (Instance != null) return;

            // Check if one already exists in the scene
#if UNITY_2023_1_OR_NEWER
            var existing = UnityEngine.Object.FindAnyObjectByType<StoryFlowManager>();
#else
            var existing = UnityEngine.Object.FindObjectOfType<StoryFlowManager>();
#endif
            if (existing != null) return;

            // Auto-create
            var go = new GameObject("[StoryFlow Manager]");
            go.AddComponent<StoryFlowManager>();
        }

        // =====================================================================
        // Lifecycle
        // =====================================================================

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // A scene-placed manager losing the race to the auto-created instance
                // hands over its explicitly assigned project before being destroyed.
                if (Project != null && !Instance.HasProject())
                    Instance.SetProject(Project);

                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Auto-discover project if not assigned
            if (Project == null)
                Project = FindProjectAsset();

            if (Project != null)
                InitializeProject();
            else
                LogDiscoveryFailure();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Finds the StoryFlowProjectAsset in the project. Checks the explicit
        /// StoryFlowSettings.DefaultProject assignment first (works in player builds;
        /// the importer sets it automatically), then Resources, then all loaded assets.
        /// In the editor, uses AssetDatabase as a final fallback to find assets that
        /// aren't currently loaded in memory.
        /// </summary>
        private static StoryFlowProjectAsset FindProjectAsset()
        {
            // Explicit assignment via settings (the settings asset lives in Resources,
            // so it ships in builds and anchors the project reference)
            var settings = StoryFlowSettings.Instance;
            if (settings != null && settings.DefaultProject != null)
                return settings.DefaultProject;

            // Try Resources folder (fast)
            var fromResources = Resources.Load<StoryFlowProjectAsset>("Project");
            if (fromResources != null) return fromResources;

            // Scan all loaded ScriptableObjects (works for assets loaded via addressables or direct reference)
            var all = Resources.FindObjectsOfTypeAll<StoryFlowProjectAsset>();
            if (all.Length > 0) return all[0];

#if UNITY_EDITOR
            // Editor fallback: use AssetDatabase to find unloaded assets
            var guids = UnityEditor.AssetDatabase.FindAssets("t:StoryFlowProjectAsset");
            foreach (var guid in guids)
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(path);
                if (asset != null) return asset;
            }
#endif

            return null;
        }

        /// <summary>
        /// Logs a warning when startup discovery finds no project, with guidance
        /// matching where the problem can actually be fixed. In the editor the
        /// AssetDatabase fallback means this only fires when nothing is imported;
        /// in a player it usually means no build-visible anchor exists.
        /// </summary>
        private static void LogDiscoveryFailure()
        {
#if UNITY_EDITOR
            Debug.LogWarning("[StoryFlow] No StoryFlow Editor project asset found at startup. " +
                             "Import a project via Tools > StoryFlow > Import Project. " +
                             "Discovery retries when a dialogue starts.");
#else
            Debug.LogWarning("[StoryFlow] No StoryFlow Editor project found in this build. " +
                             "Assign Default Project in Edit > Project Settings > StoryFlow and rebuild " +
                             "(plugin 1.2.2+ sets it automatically on import), reference the project " +
                             "asset from a scene or call StoryFlowManager.SetProject(). " +
                             "Discovery retries when a dialogue starts.");
#endif
        }

        // =====================================================================
        // Project Initialization
        // =====================================================================

        /// <summary>
        /// Assigns a new project asset and reinitializes all shared state.
        /// </summary>
        public void SetProject(StoryFlowProjectAsset project)
        {
            using (BeginContentUpdate(Project))
            {
                if (project == null)
                {
                    Debug.LogWarning("[StoryFlow] SetProject called with null project.");
                    return;
                }

                Project = project;
                InitializeProject();
            }
        }

        /// <summary>
        /// Initializes (or re-initializes) shared runtime state from the assigned project.
        /// Deep-copies global variables and character data so runtime mutations
        /// do not affect the source ScriptableObject assets.
        /// </summary>
        private void InitializeProject()
        {
            // The language can MOVE here (the snap branch below), and a game that swapped
            // projects mid-session needs telling. Captured before anything changes; compared at
            // the very end.
            var languageOnEntry = _currentLanguage;

            // THE LANGUAGE FIRST, because everything seeded below is read in it. The player's
            // choice SURVIVES a re-set of a project that still carries it (the HTML runtime's
            // first-wins posture: re-installing content mid-game must not undo a choice); a
            // project that does not carry the current code snaps to that project's source
            // language, so a game can never be left reading a language nothing ships. For a
            // project with no localization sidecar the only code that resolves is its source
            // language, so this is "en" -> "en" and changes nothing.
            //
            // THE SNAP EVENT IS NOT RAISED HERE, deliberately — see the end of this method.
            // Everything below is read in the language this line just set, so a handler running
            // at this point would see the OUTGOING project's globals, characters and .sfd seed
            // under the INCOMING project's language.
            var carried = _hasEstablishedLanguage ? Project.ResolveLanguageCode(_currentLanguage) : null;
            _currentLanguage = string.IsNullOrEmpty(carried) ? Project.SourceLanguage : carried;
            _hasEstablishedLanguage = true;

            DeepCopyGlobalVariables();
            DeepCopyRuntimeCharacters();
            BuildDataAssetSeed();
            UsedOnceOnlyOptions.Clear();

            Debug.Log($"[StoryFlow] Project initialized: \"{Project.Title}\" " +
                      $"({GlobalVariables.Count} global variables, {RuntimeCharacters.Count} characters, " +
                      $"{DataAssetSeed.Count} data assets)");

            // EVERYTHING IS SEEDED, so a handler can read the project it was told about. An
            // install that carried the player's choice forward moves nothing and is silent; one
            // that SNAPPED because this project cannot carry the old code raises, because that is
            // a real change to what the player is reading. At boot this usually reaches nobody,
            // which is fine — the case it exists for is a mid-session swap, and GetLanguage is
            // how a handler learns the language it started in.
            if (_currentLanguage != languageOnEntry)
            {
                OnLanguageChanged?.Invoke(_currentLanguage);
            }
        }

        private void DeepCopyGlobalVariables()
        {
            GlobalVariables.Clear();

            if (Project == null) return;

            foreach (var kvp in Project.GlobalVariables)
            {
                GlobalVariables[kvp.Key] = new StoryFlowVariable(kvp.Value);
            }
        }

        private void DeepCopyRuntimeCharacters()
        {
            RuntimeCharacters.Clear();
            CharacterIdBridge.Clear();

            if (Project == null) return;

            foreach (var kvp in Project.Characters)
            {
                // Deep copy the character asset into runtime data so mutations
                // do not affect the source ScriptableObject.
                RuntimeCharacters[kvp.Key] = kvp.Value.CreateRuntimeData();
            }

            // The bridge moves with the characters it keys into: values are plain strings,
            // so a shallow copy is already isolation from the project asset.
            foreach (var kvp in Project.CharacterIdBridge)
            {
                CharacterIdBridge[kvp.Key] = kvp.Value;
            }

            // HERE, at the one place records are rebuilt, and not at any caller: CreateRuntimeData
            // seeds Name with the string-table KEY, so every rebuild path - InitializeProject,
            // ResetRuntimeCharacters, ResetAllState and whatever comes next - has to resolve it or
            // a speaker label reads "char_name_1". The first cut refreshed only in
            // InitializeProject and both resets shipped keys. _currentLanguage is settled before
            // every caller reaches this: InitializeProject sets it first, and the resets
            // deliberately leave it alone.
            RefreshRuntimeCharacterNames();
        }

        /// <summary>
        /// Rebuilds the Data Asset seed from the project and drops every session write.
        /// The two always move together: a fresh seed is a fresh session, and an overlay
        /// entry against a seed that no longer carries its asset is unreadable anyway.
        ///
        /// This is also where the host-API refusal latch RE-ARMS, and it is the only place it
        /// needs to: both re-arm points the latch has — a new project (SetProject, and the
        /// discovery retry behind it) and ResetAllState — reach the seed through here. A latch
        /// that survived a project swap would suppress a warning about a variable that now
        /// genuinely does not exist, which is the one moment the author most needs to hear it.
        /// </summary>
        private void BuildDataAssetSeed()
        {
            StoryFlowDataAssetStore.BuildSeed(Project, DataAssetSeed);
            StoryFlowDataAssetStore.ResetOverlay(DataAssetOverlay);
            DataAssetRefusals.Clear();
        }

        /// <summary>
        /// Called after a host write to the globals, the characters or the language. Every live
        /// context drops the node results it kept for the rest of its processing pass before it
        /// next evaluates, so a read later in the same pass sees the write, as one after a node's
        /// write does. The signal is the revision the .sfd writes already advance, which every
        /// context checks (StoryFlowExecutionContext.GetNodeRuntimeState). A project install and
        /// ResetAllState reach it through the overlay reset above.
        /// </summary>
        private void NotifySharedStateChanged()
        {
            StoryFlowDataAssetStore.NotifyChanged(DataAssetOverlay);
        }

        /// <summary>
        /// The Data Asset store as one reference, for an execution context to hold. Minted
        /// per call rather than cached, so it can never outlive or disagree with the maps
        /// it points at.
        /// </summary>
        internal StoryFlowDataAssetStoreRef GetDataAssetStore()
        {
            return new StoryFlowDataAssetStoreRef
            {
                Seed = DataAssetSeed,
                Overlay = DataAssetOverlay
            };
        }

        /// <summary>
        /// The character tables as one reference, for the access layer's character branch
        /// (P4 contract §3). Minted per call for the same reason as
        /// <see cref="GetDataAssetStore"/> above.
        /// </summary>
        internal StoryFlowCharacterStoreRef GetCharacterStore()
        {
            return new StoryFlowCharacterStoreRef
            {
                Bridge = CharacterIdBridge,
                Characters = RuntimeCharacters
            };
        }

        // =====================================================================
        // Data Assets (.sfd) — the typed host API
        // =====================================================================
        //
        // The same surface StoryFlowComponent exposes, and deliberately: the store is
        // MANAGER-GLOBAL, so a shop panel, an inventory screen or a save menu — none of which
        // own a dialogue — would otherwise have to find a StoryFlowComponent just to use it as
        // a proxy for state that was never the component's. Both surfaces route through
        // StoryFlowDataAssetAccess, so neither can answer differently from the other; what each
        // owns is only what genuinely differs (which store, what to invalidate after a write,
        // and which language a read runs in). See that class for the binding rule, the type
        // gate and the read-any / write-scalar asymmetry.
        //
        // THE LANGUAGE A READ RUNS IN is GetLanguage() here, with no ActiveLanguageCodeFor
        // indirection: that helper exists to decide between the MANAGER'S choice and a
        // component's pre-localization field, and this is the manager. InitializeProject already
        // guarantees the value is a code the loaded project carries (it snaps to the project's
        // source language otherwise), so a project with no sidecar asks in its source language
        // and every .sfd value answers with its own text. What the language does to a read is
        // StoryFlowDataAssetStore.TryRead's business — declarations and version 2 authored
        // overrides localize, gated on the root-most declaration's Localizable flag; older
        // exports keep their overrides literal, and session writes never localize.
        //
        // Shared store writes advance the overlay revision. Every live context observes it
        // before evaluation and drops derived caches while preserving completed exec outputs.

        /// <summary>Reads a boolean .sfd variable. <paramref name="found"/> is false for every refusal.</summary>
        public bool GetDataAssetBool(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetBool(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>Reads an integer .sfd variable.</summary>
        public int GetDataAssetInt(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetInt(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>Reads a float .sfd variable.</summary>
        public float GetDataAssetFloat(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetFloat(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Reads a string-family .sfd variable: string, image, audio or character. Enum is NOT
        /// reachable here — use <see cref="GetDataAssetEnum"/>.
        /// </summary>
        public string GetDataAssetString(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetString(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Re-resolves every runtime character's display name from the string-table key it was
        /// seeded with, for the language being read now.
        ///
        /// THE PRICE OF HANDING OUT THE LIVE RECORD. Unreal and Godot keep the key on the record
        /// and resolve into a per-line dialogue-state snapshot, so a switch reaches names for free
        /// at the next line. This plugin hands StoryFlowDialogueState.Character out BY REFERENCE -
        /// pinned in four tests, and what makes a mid-dialogue SetCharacterVar visible without
        /// rebuilding a state - so the resolved text lives on that record and something has to
        /// refresh it. This is that something, and it runs at exactly the two moments the answer
        /// can change: a project install and a language switch.
        ///
        /// A RECORD WITH NO KEY IS SKIPPED, which is the provenance rule the .sfd read door
        /// applies to session writes: a name a script has written is live data, not content, and
        /// must survive a switch verbatim rather than being overwritten by the authored one.
        /// </summary>
        private void RefreshRuntimeCharacterNames()
        {
            foreach (var character in RuntimeCharacters.Values)
            {
                if (character == null || string.IsNullOrEmpty(character.NameKey)) continue;
                // The one shared ladder every resolve door in this plugin runs, with no script
                // tier: a character's name is project-scoped, and the manager has no current
                // script to consult.
                character.Name = StoryFlowExecutionContext.LookUpLocalizedIn(
                    Project, null, character.NameKey, _currentLanguage) ?? character.NameKey;
            }
        }

        /// <summary>
        /// The .sfd Data Asset with this id, or with this display NAME when the string is not an
        /// id.
        ///
        /// Every Data Asset accessor takes an asset REFERENCE, which code gets by wiring the asset
        /// into a field. That is the right shape when the asset is known at design time and no
        /// shape at all when it is not — a save-slot screen, a data-driven inventory, or anything
        /// picking an asset from a string.
        ///
        /// AN AMBIGUOUS NAME RESOLVES TO NULL, deliberately, and warns: two assets can share a
        /// display name, and picking one would be picking silently and differently per import
        /// order. Ids are unique, which is what the warning tells the caller to use. A plain miss
        /// is null with no warning — asking whether an asset exists is a legitimate question.
        ///
        /// Matches the Godot plugin, whose accessors have always taken an id-or-name string.
        /// </summary>
        public StoryFlowDataAssetAsset FindDataAsset(string idOrName)
        {
            if (Project == null || string.IsNullOrEmpty(idOrName)) return null;

            // The id is the key, so try it first and answer without scanning.
            var byId = Project.GetDataAsset(idOrName);
            if (byId != null) return byId;

            // Then the display name, which is NOT unique — so the whole scan runs rather than
            // stopping at the first hit. Stopping early would make the answer depend on list
            // order, which is the silent pick this exists to refuse.
            StoryFlowDataAssetAsset matched = null;
            foreach (var asset in Project.DataAssetReferences)
            {
                if (asset == null || asset.DisplayName != idOrName) continue;
                if (matched != null)
                {
                    Debug.LogWarning($"[StoryFlow] Data Asset name \"{idOrName}\" is ambiguous - it " +
                                     $"matches at least \"{matched.Id}\" and \"{asset.Id}\". Use the asset id.");
                    return null;
                }
                matched = asset;
            }
            return matched;
        }

        /// <summary>
        /// Every variable name the asset's chain DECLARES, root-most ancestor first (contract
        /// §11.1). The manager half of the pair — see StoryFlowComponent.GetDataAssetVariableNames
        /// for why callers should use this rather than walking ParentId themselves.
        /// </summary>
        public List<string> GetDataAssetVariableNames(StoryFlowDataAssetAsset asset)
        {
            if (asset == null) return new List<string>();
            return StoryFlowDataAssetStore.VariableNames(DataAssetSeed, asset.Id);
        }

        /// <summary>
        /// Replaces a Data Asset's ARRAY variable with these elements. True when the write landed.
        ///
        /// The container half of the surface, which used to be read-only: every type could be READ
        /// and only scalars written, so a Data Asset holding a list was a list host code could not
        /// edit. TYPED CONTAINER SETTERS, NOT A VARIANT ONE — a StoryFlowVariant cannot say whether
        /// it is an array, so a variant setter could not tell an empty-array write from a scalar
        /// passed by mistake, and the second leaves a value nothing can read. The shape is in the
        /// SIGNATURE here, so there is nothing to infer.
        ///
        /// A mismatched element refuses the WHOLE write rather than landing a partial list. An
        /// empty list is a legitimate write and clears the variable.
        /// </summary>
        public bool SetDataAssetArrayVariable(StoryFlowDataAssetAsset asset, string variableName, List<StoryFlowVariant> elements)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetArray(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, elements);
        }

        /// <summary>
        /// Replaces a Data Asset's MAP variable with these entries. The map twin of
        /// <see cref="SetDataAssetArrayVariable"/> — parallel lists mirror the map getters' shape,
        /// and a length mismatch refuses rather than truncating to the shorter.
        /// </summary>
        public bool SetDataAssetMapVariable(StoryFlowDataAssetAsset asset, string variableName,
            List<StoryFlowVariant> keys, List<StoryFlowVariant> values)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetMap(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, keys, values);
        }

        /// <summary>Reads an enum .sfd variable as its value name.</summary>
        public string GetDataAssetEnum(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetEnum(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Reads ANY .sfd variable, arrays and maps included, as a DETACHED copy. Read-only:
        /// there is no matching setter (see StoryFlowDataAssetAccess).
        /// </summary>
        public StoryFlowVariant GetDataAssetVariant(
            StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetVariant(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), Project, GetLanguage(),
                asset, variableName, out found);
        }

        /// <summary>Writes a boolean .sfd variable at the referenced asset's own level.</summary>
        public bool SetDataAssetBool(StoryFlowDataAssetAsset asset, string variableName, bool value)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetBool(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value);
        }

        /// <summary>Writes an integer .sfd variable.</summary>
        public bool SetDataAssetInt(StoryFlowDataAssetAsset asset, string variableName, int value)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetInt(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value);
        }

        /// <summary>Writes a float .sfd variable.</summary>
        public bool SetDataAssetFloat(StoryFlowDataAssetAsset asset, string variableName, float value)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetFloat(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value);
        }

        /// <summary>
        /// Writes a string-family .sfd variable (string / image / audio / character). Enum
        /// declarations are refused here — use <see cref="SetDataAssetEnum"/>.
        /// </summary>
        public bool SetDataAssetString(StoryFlowDataAssetAsset asset, string variableName, string value)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetString(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value);
        }

        /// <summary>Writes an enum .sfd variable by value name.</summary>
        public bool SetDataAssetEnum(StoryFlowDataAssetAsset asset, string variableName, string value)
        {
            using var mutation = BeginHostMutation();
            return StoryFlowDataAssetAccess.SetEnum(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value);
        }

        // =====================================================================
        // Characters (by character FILE id — P4) — the host mirror
        // =====================================================================
        //
        // The same five StoryFlowComponent carries, for game code that owns no dialogue —
        // the same reason the .sfd surface above is mirrored (Unity's V2 posture: the
        // manager carries per-variable APIs). The component's five prefer its live
        // context's tables; these read the manager's own — the SAME dictionaries by
        // reference in a running game, so the two surfaces cannot come apart. Ids resolve
        // through THE resolution point (ResolveCharacterKeyIn) with the null warn latch:
        // there is no context out here to own the once-per-run latch, so a degraded id
        // logs on every call (the established outside-dialogue posture — fail open). An
        // unresolvable id through the variable pair therefore logs TWO unlatched lines
        // per call — the resolution point's reason, then the accessor's not-found.
        // Deliberate: the lines carry different information (why the id degraded; which
        // call refused), and suppressing the second on the id lane would silence the
        // only line that names the call.
        //
        // THREE deliberate postures, each an existing precedent rather than a new rule —
        // the first two asymmetries against the component's five, the third shared WITH
        // them:
        //  - VALUES COME BACK STORED, VERBATIM: a Name that is a string-table key stays a
        //    key, exactly as ExportState and the .sfd surface's character branch answer
        //    it. Language resolution is a component concern (LanguageCode lives there), so
        //    the component's GetCharacterVariable/ById is the language-aware door.
        //  - NO EVENTS: the manager has none to raise (and amendment A2(b) keeps
        //    OnCharacterVariableChanged node-lane only regardless). A write still drops
        //    what live passes kept, as its .sfd setters do (NotifySharedStateChanged).
        //  - LIVE VARIANTS out of the variable getter: a declared variable's variant
        //    comes back LIVE — mutating it writes through to the character — and only
        //    the builtin arms build fresh ones. Unlike the .sfd surface above, this
        //    getter does not detach: the component's pre-P4 GetCharacterVariable never
        //    did, and both ById twins inherit that ownership.

        /// <summary>
        /// The live runtime character a character FILE id resolves to, through the id
        /// bridge. <paramref name="found"/> is false for a dangling id (no bridge entry)
        /// and for an id whose record is not among the loaded runtime characters
        /// (amendment A3(a)); <see cref="GetCharacterPathById"/> can still answer in that
        /// second case, because the bridge itself is project-derived.
        /// </summary>
        public StoryFlowCharacterData GetCharacterById(string characterId, out bool found)
        {
            var recordKey = StoryFlowExecutionContext.ResolveCharacterKeyIn(
                CharacterIdBridge, RuntimeCharacters, characterId, null, Project);
            found = RuntimeCharacters.TryGetValue(recordKey, out var character);
            return character;
        }

        /// <summary>
        /// The character record key for a character FILE id — a PURE BRIDGE LOOKUP,
        /// deliberately NOT the resolution point (amendment A3(a)): it answers for any
        /// indexed id whether or not the record is loaded, and never warns. An existence
        /// query is not a degraded resolution, and the resolution point's fall-through
        /// would answer a normalized spelling of the id instead of not-found. The key
        /// comes back verbatim (lowercase, forward-slash — this plugin's store form).
        /// </summary>
        public string GetCharacterPathById(string characterId, out bool found)
        {
            if (!string.IsNullOrEmpty(characterId) &&
                CharacterIdBridge.TryGetValue(characterId, out var recordKey))
            {
                found = true;
                return recordKey;
            }

            found = false;
            return "";
        }

        /// <summary>
        /// Record keys of every LOADED character, in map order (no sort promise) — the
        /// amendment A4 enumeration surface; see the component twin for why by-id
        /// enumeration is deliberately not provided and why in this engine the loaded set
        /// always equals the project's (merge loads never remove).
        /// </summary>
        public List<string> GetCharacterPaths()
        {
            return new List<string>(RuntimeCharacters.Keys);
        }

        /// <summary>
        /// A character variable by character FILE id and variable NAME (amendment A1).
        /// cf_name / cf_image alias the Name / Image builtins (amendment A2(a)); both
        /// answer their STORED value verbatim (see the section header). Null, with a
        /// warning, for an unresolvable id or an undeclared name.
        ///
        /// NOTE the pair's split for a custom variable literally named name/image (any
        /// casing): this getter's case-insensitive builtin arms SHADOW it, while the
        /// setter's cf_-only rewrite still writes it. That is INHERITED per lane from the
        /// component's pre-P4 path APIs — GetCharacterVariable always had the
        /// case-insensitive builtin arms, SetCharacterVariable never did — not an
        /// accident of this mirror (see StoryFlowCharacterTokens' two-tier design).
        ///
        /// OWNERSHIP: a declared variable's variant comes back LIVE — mutating it writes
        /// through to the character — while the builtin arms build fresh variants. Unlike
        /// the .sfd surface above, this getter does not detach (the pre-P4 path API's
        /// ownership, inherited).
        /// </summary>
        public StoryFlowVariant GetCharacterVariableById(string characterId, string variableName)
        {
            var character = GetCharacterById(characterId, out var found);
            if (!found)
            {
                Debug.LogWarning($"[StoryFlow] GetCharacterVariableById: character id \"{characterId}\" not found.");
                return null;
            }

            // First-tier aliases (the builtin arms below are case-insensitive like the
            // component's — see StoryFlowCharacterTokens for the two-tier design).
            if (StoryFlowCharacterTokens.IsCharacterNameBuiltin(variableName))
            {
                return StoryFlowVariant.String(character.Name ?? "");
            }
            if (StoryFlowCharacterTokens.IsCharacterImageBuiltin(variableName))
            {
                return StoryFlowVariant.String(character.ImageAssetKey ?? "");
            }

            var v = character.FindVariableByName(variableName);
            if (v != null)
                return v.Value;

            Debug.LogWarning($"[StoryFlow] GetCharacterVariableById: variable \"{variableName}\" not found on character id \"{characterId}\".");
            return null;
        }

        /// <summary>
        /// Sets a character variable by character FILE id and variable NAME. Warns and
        /// no-ops when the character does not declare the variable — a write NEVER creates
        /// one (amendment A3(b)). No builtin write arms, matching the component's
        /// SetCharacterVariable (pre-P4 posture; the .sfd surface's character branch is
        /// the API route that writes Name/Image).
        /// </summary>
        public void SetCharacterVariableById(string characterId, string variableName, StoryFlowVariant value)
        {
            using var mutation = BeginHostMutation();
            var character = GetCharacterById(characterId, out var found);
            if (!found)
            {
                Debug.LogWarning($"[StoryFlow] SetCharacterVariableById: character id \"{characterId}\" not found.");
                return;
            }

            // Second-tier alias (the list search below is case-sensitive): only the
            // reserved cf_ tokens rewrite — see RewriteCfTokensOnly for why.
            variableName = StoryFlowCharacterTokens.RewriteCfTokensOnly(variableName);

            var v = character.FindVariableByName(variableName);
            if (v != null)
            {
                v.Value = value ?? new StoryFlowVariant();
                // Also update the quick-lookup dictionary, as the component's twin does.
                character.Variables[variableName] = v.Value;
                NotifySharedStateChanged();
                return;
            }

            Debug.LogWarning($"[StoryFlow] SetCharacterVariableById: variable \"{variableName}\" not found on character id \"{characterId}\".");
        }

        // =====================================================================
        // Localization (spec §9) — the player's language, game-wide
        // =====================================================================
        //
        // ONE surface, not the mirrored pair the .sfd and character sections above carry. The
        // language is a single game-wide value rather than per-variable state, so a second door
        // on StoryFlowComponent would be two names for one field — the component keeps only its
        // pre-localization LanguageCode, which a localized project ignores.

        /// <summary>
        /// Raised when the language MOVES, with the code it moved to. The one signal a game's own
        /// language menu needs: nothing in this plugin repaints text that is already on screen,
        /// so a switch reaches a read at the next read and everything else is the game's to
        /// refresh.
        ///
        /// IT FIRES WHEN THE LANGUAGE ACTUALLY MOVES, AND NEVER OTHERWISE. A refused code raises
        /// nothing (it changed nothing) and neither does re-setting the language already active.
        /// A project install raises it only when the install MOVED the language — which happens
        /// when the incoming project cannot carry the code the player was on, so it snaps to that
        /// project's source language.
        ///
        /// ORDERING: whatever a handler can observe is already the new state. The language is
        /// assigned before the event, so <see cref="GetLanguage"/> answers the new code; and from
        /// an install the WHOLE project has been seeded first, so a handler reading a .sfd value,
        /// a global or a character sees the project it was just told about. A handler that
        /// re-enters <see cref="SetLanguage"/> is measured against the new value, so it either
        /// no-ops or changes again and raises again.
        ///
        /// There is no UnityEvent twin. Every StoryFlowComponent event has one; the manager has
        /// none, and adding the first to hang a single event off it buys less than it costs.
        /// Bind this in code.
        /// </summary>
        public event Action<string> OnLanguageChanged;

        /// <summary>
        /// Switches the language every StoryFlow string is read in. True when the game is now
        /// reading <paramref name="languageCode"/>.
        ///
        /// AN UNKNOWN OR EMPTY CODE IS A NO-OP: it warns, changes nothing and returns false.
        /// Falling back to the default instead would let a typo silently move the player out of
        /// the language they picked, and a caller that wants to know can read
        /// <see cref="GetLanguage"/>. The codes this accepts are exactly the rows
        /// <see cref="GetLanguages"/> returns, matched case-insensitively with the REGISTERED
        /// casing winning; a project with no localization sidecar accepts only its source
        /// language, so this is a no-op there by construction rather than by a special case.
        ///
        /// WHAT MOVES, AND WHEN. Everything this plugin resolves AT READ TIME follows
        /// immediately — dialogue titles, text, text blocks, option labels, string and enum
        /// variable values, character string variables, map and array elements — because this
        /// engine keeps string-table KEYS in its runtime state and resolves them per read. The
        /// seed-time posture the sibling engines document therefore has almost no surface here:
        /// initial values are not pre-resolved at load, so a mid-session switch reaches them
        /// too. Authored character display names are refreshed from NameKey before the
        /// language event; player-written names have no key and remain literal.
        ///
        /// PERSISTENCE IS THE GAME'S. This plugin keeps the choice for the SESSION only, and
        /// deliberately: it has no player-settings lane of its own, and the save envelope
        /// carries story state a slot owns (globals, characters, once-only options, the .sfd
        /// overlay) — a language is not that kind of thing. It must survive with no save file
        /// at all, apply before any save is loaded, and not differ per slot. The HTML runtime
        /// reaches the same conclusion and keeps it beside its volume settings rather than in
        /// the envelope. In Unity that lane already exists and belongs to the game: persist the
        /// code with your own settings (PlayerPrefs or your own save) and call this once at
        /// boot. It also survives <see cref="ResetAllState"/> for the same reason.
        /// </summary>
        public bool SetLanguage(string languageCode)
        {
            var next = Project != null ? Project.ResolveLanguageCode(languageCode) : "";
            if (string.IsNullOrEmpty(next))
            {
                Debug.LogWarning($"[StoryFlow] SetLanguage: unknown language \"{languageCode}\", " +
                                 $"staying on \"{_currentLanguage}\".");
                return false;
            }

            _hasEstablishedLanguage = true;
            if (next != _currentLanguage)
            {
                // ASSIGN, THEN RAISE. A handler must never observe a half-applied switch:
                // GetLanguage has to answer the new code inside the handler, and a handler that
                // re-enters SetLanguage has to be measured against the new value so it no-ops
                // instead of recursing.
                _currentLanguage = next;
                // BEFORE the event, for the same reason the assignment is: a handler must see the
                // new state, and a speaker label is part of it.
                RefreshRuntimeCharacterNames();
                // What a pass kept was read in the old language.
                NotifySharedStateChanged();
                Debug.Log($"[StoryFlow] Language set to \"{_currentLanguage}\".");
                OnLanguageChanged?.Invoke(_currentLanguage);
            }
            return true;
        }

        /// <summary>
        /// The language code every StoryFlow string is currently read in. The loaded project's
        /// source language until set.
        /// </summary>
        public string GetLanguage()
        {
            return _currentLanguage;
        }

        /// <summary>
        /// Every language the player can be switched to: the SOURCE language first, then the
        /// author's registry order — the list a game's own language picker draws.
        ///
        /// The source row's Name is its Code: the registry stores a display label for target
        /// languages only, because the source language's text lives in the documents
        /// themselves. EMPTY for a project with no localization sidecar, which is how a game
        /// asks "is this project localized at all" without reading a key count.
        /// </summary>
        public List<StoryFlowProjectAsset.LanguageEntry> GetLanguages()
        {
            var languages = new List<StoryFlowProjectAsset.LanguageEntry>();
            if (Project == null || !Project.HasLocalization) return languages;

            // Emitted only when there IS a source language, so a hand-edited sidecar with a
            // blank one cannot produce a row a picker would draw and SetLanguage would refuse.
            if (!string.IsNullOrEmpty(Project.SourceLanguage))
            {
                languages.Add(new StoryFlowProjectAsset.LanguageEntry
                {
                    Code = Project.SourceLanguage,
                    Name = Project.SourceLanguage
                });
            }

            foreach (var language in Project.LanguageEntries)
            {
                if (language == null || string.IsNullOrEmpty(language.Code)) continue;
                languages.Add(new StoryFlowProjectAsset.LanguageEntry
                {
                    Code = language.Code,
                    Name = string.IsNullOrEmpty(language.Name) ? language.Code : language.Name
                });
            }

            return languages;
        }

        // =====================================================================
        // Public Accessors
        // =====================================================================

        /// <summary>
        /// Returns the current project asset, or null if none could be found.
        /// While no project is assigned, retries auto-discovery so projects that
        /// become loadable after startup (scene references, addressables) are found.
        /// </summary>
        public StoryFlowProjectAsset GetProject()
        {
            RetryDiscoveryIfNeeded();
            return Project;
        }

        /// <summary>Returns true if a project asset is assigned or discoverable.</summary>
        public bool HasProject()
        {
            RetryDiscoveryIfNeeded();
            return Project != null;
        }

        /// <summary>
        /// Re-runs auto-discovery while no project is assigned. Cheap when a project
        /// is present (single null check); only scans while the project is missing.
        /// </summary>
        private void RetryDiscoveryIfNeeded()
        {
            if (Project != null) return;

            Project = FindProjectAsset();
            if (Project != null)
                InitializeProject();
        }

        /// <summary>
        /// Gets a script asset by its path from the current project, or by a path it had
        /// before it moved or was renamed in StoryFlow Editor, with a warning
        /// (StoryFlowProjectAsset.GetScriptByPath).
        /// Returns null if the project is not set or the path is not found.
        /// </summary>
        public StoryFlowScriptAsset GetScript(string path)
        {
            return Project != null ? Project.GetScriptByPath(path) : null;
        }

        /// <summary>
        /// Returns a list of all script paths registered in the current project.
        /// </summary>
        public List<string> GetAllScriptPaths()
        {
            return Project != null ? Project.GetAllScriptPaths() : new List<string>();
        }

        // =====================================================================
        // Save / Load
        // =====================================================================

        /// <summary>
        /// Serializes current story state (global variables, character variables, once-only
        /// options) to a JSON string in the unified cross-engine format.
        ///
        /// Intended for hosts that persist state themselves, for example alongside their own
        /// save data in a cloud provider. The returned string is the same payload SaveToSlot
        /// writes to disk.
        /// </summary>
        public string ExportState()
        {
            return StoryFlowStateSerializer.Serialize(
                GlobalVariables, RuntimeCharacters, UsedOnceOnlyOptions, DataAssetSeed, DataAssetOverlay);
        }

        /// <summary>
        /// Applies story state previously produced by <see cref="ExportState"/>.
        ///
        /// Never throws and never partially applies: the blob is parsed in full before
        /// anything is committed. The load is lenient. Global variables and characters start
        /// from the project, as a new game has them, and the blob's values overwrite matching
        /// entries their declarations still take. Unknown ids are ignored and entries absent
        /// from the blob keep their project value, so a blob saved before a story update still
        /// loads after it. The project asset stays authoritative for schema; only values come
        /// from the blob.
        ///
        /// Refuses while a dialogue is active. Returns false on empty, null or malformed input.
        /// </summary>
        public bool ImportState(string stateJson)
        {
            if (string.IsNullOrWhiteSpace(stateJson))
            {
                Debug.LogWarning("[StoryFlow] ImportState called with null or empty state.");
                return false;
            }

            if (_activeDialogueCount > 0)
            {
                Debug.LogError("[StoryFlow] Cannot import state while dialogue is active. " +
                               "Stop all dialogues before importing.");
                return false;
            }

            // Stage first. A truncated blob must never leave story state half applied.
            var snapshot = StoryFlowStateSerializer.Deserialize(stateJson);
            if (snapshot == null)
            {
                Debug.LogWarning("[StoryFlow] ImportState could not parse the supplied state.");
                return false;
            }

            ApplySnapshot(snapshot);
            return true;
        }

        /// <summary>
        /// Commits a parsed snapshot onto live state, the way the HTML runtime and the Unreal and
        /// Godot plugins load: global variables and characters start from the project, as a new
        /// game has them, and take the snapshot's values where their declarations still take them.
        /// A variable or character the snapshot does not carry, one added since among them, keeps
        /// its project value rather than this session's. A saved value whose variable changed type,
        /// array shape or map key or value type since, or holds an enum option the declaration has
        /// lost, is skipped and the project's value stands. Type, KeyType, ValueType and enum value
        /// lists always stay as the project asset declared them. Character name and image are
        /// values too, since SetCharacterVar mutates both mid-story, but an authored name keeps the
        /// project's name. A character saved under a key it had before it moved in StoryFlow Editor
        /// loads at its key now (<see cref="MovedCharacterKeys"/>).
        /// </summary>
        private void ApplySnapshot(StoryFlowStateSnapshot snapshot)
        {
            if (Project != null)
            {
                DeepCopyGlobalVariables();
                DeepCopyRuntimeCharacters();
            }

            foreach (var kvp in snapshot.GlobalValues)
            {
                if (!GlobalVariables.TryGetValue(kvp.Key, out var declaration))
                {
                    // Quiet, like the dropped Data Asset value below: the expected residue of a
                    // deleted variable.
                    Debug.Log($"[StoryFlow] Save load dropped global variable \"{kvp.Key}\" - " +
                              "the project no longer declares it.");
                    continue;
                }
                if (!SavedValueFits(kvp.Value, declaration))
                {
                    Debug.Log($"[StoryFlow] Save load kept the project's value of global variable " +
                              $"\"{declaration.Name}\" - the saved value no longer fits it.");
                    continue;
                }
                declaration.Value = kvp.Value;
            }

            var movedKeys = MovedCharacterKeys(snapshot);
            string LoadedKey(string savedKey) => movedKeys.TryGetValue(savedKey, out var key) ? key : savedKey;

            var savedCharacters = new HashSet<string>(snapshot.CharacterNames.Keys);
            savedCharacters.UnionWith(snapshot.CharacterImages.Keys);
            savedCharacters.UnionWith(snapshot.CharacterValues.Keys);
            foreach (var path in savedCharacters)
            {
                // A character saved under a key it had before it moved loads at its key now.
                if (RuntimeCharacters.ContainsKey(LoadedKey(path))) { continue; }
                // A warning, like the dropped Data Asset below: a save that outlived a whole
                // character is a change to the project worth saying once.
                Debug.LogWarning($"[StoryFlow] Save load dropped character \"{path}\" - " +
                                 "no such character in this project.");
            }

            foreach (var nameEntry in snapshot.CharacterNames)
            {
                // A name the story wrote comes back. An authored one, which the snapshot carries
                // with its key, keeps the project's name: no runtime write produces one, so the
                // saved copy can only be the project's own key, or an older export's key that no
                // longer resolves. Old saves carried only the resolved name and cannot tell the
                // two apart, so theirs counts as written and is preserved as literal data.
                if (snapshot.CharacterNameKeys.ContainsKey(nameEntry.Key)) { continue; }
                if (RuntimeCharacters.TryGetValue(LoadedKey(nameEntry.Key), out var characterData))
                {
                    characterData.Name = nameEntry.Value;
                    characterData.NameKey = null;
                }
            }

            foreach (var imageEntry in snapshot.CharacterImages)
            {
                if (RuntimeCharacters.TryGetValue(LoadedKey(imageEntry.Key), out var characterData))
                {
                    // Only the asset key is restored. The Sprite re-resolves from it on the
                    // next dialogue render, exactly as after a SetCharacterVar Image.
                    characterData.ImageAssetKey = imageEntry.Value;
                }
            }

            foreach (var charEntry in snapshot.CharacterValues)
            {
                if (!RuntimeCharacters.TryGetValue(LoadedKey(charEntry.Key), out var characterData)) { continue; }

                foreach (var varEntry in charEntry.Value)
                {
                    // The unified format keys character variables by name.
                    StoryFlowVariable declaration = null;
                    foreach (var charVar in characterData.VariablesList)
                    {
                        if (charVar.Name == varEntry.Key) { declaration = charVar; break; }
                    }
                    if (declaration == null)
                    {
                        Debug.Log($"[StoryFlow] Save load dropped variable \"{varEntry.Key}\" of character " +
                                  $"\"{charEntry.Key}\" - the character no longer declares it.");
                        continue;
                    }
                    if (!SavedValueFits(varEntry.Value, declaration))
                    {
                        Debug.Log($"[StoryFlow] Save load kept the project's value of variable \"{varEntry.Key}\" " +
                                  $"of character \"{charEntry.Key}\" - the saved value no longer fits it.");
                        continue;
                    }
                    declaration.Value = varEntry.Value;
                    characterData.Variables[declaration.Name] = declaration.Value;
                }
            }

            UsedOnceOnlyOptions.Clear();
            foreach (var key in snapshot.UsedOnceOnlyOptions)
            {
                UsedOnceOnlyOptions.Add(key);
            }

            ApplyDataAssetValues(snapshot.DataAssetValues);
        }

        /// <summary>
        /// The key each character saved under an old key loads at: the key it moved or was renamed to in StoryFlow
        /// Editor since the save (the project's CharacterAliases). A saved key a character has stays, so a real
        /// character always wins. So does an old key whose new key the save holds as well, whose own entry loads there.
        /// When more than one saved key leads to the same character, each stays at its own key, so what loads never
        /// depends on the save's order. A key that stays where no character is loads nothing, as before. The save
        /// needs no update: its next write is under the new key.
        /// </summary>
        private Dictionary<string, string> MovedCharacterKeys(StoryFlowStateSnapshot snapshot)
        {
            var moved = new Dictionary<string, string>(StringComparer.Ordinal);
            if (Project == null || Project.CharacterAliases.Count == 0) return moved;

            // Every saved key, in one order whatever the save's
            var saved = new SortedSet<string>(snapshot.CharacterNames.Keys, StringComparer.Ordinal);
            saved.UnionWith(snapshot.CharacterImages.Keys);
            saved.UnionWith(snapshot.CharacterValues.Keys);

            var arrivals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string key in saved)
            {
                if (RuntimeCharacters.ContainsKey(key)) continue;
                var alias = Project.CharacterAliases.Find(item => item.From == key);
                if (alias == null || !RuntimeCharacters.ContainsKey(alias.To) || saved.Contains(alias.To)) continue;
                moved[key] = alias.To;
                arrivals.TryGetValue(alias.To, out int count);
                arrivals[alias.To] = count + 1;
            }

            foreach (string key in saved)
            {
                if (!moved.TryGetValue(key, out string to)) continue;
                if (arrivals[to] > 1)
                {
                    moved.Remove(key);
                    continue;
                }
                Debug.Log($"[StoryFlow] Loading the save put character \"{key}\" at \"{to}\", where it moved in " +
                          "StoryFlow Editor.");
            }
            return moved;
        }

        /// <summary>
        /// Whether a saved value can stand in for its declaration's: the same type, array shape and
        /// map key and value types (what the HTML runtime's mergeSavedVariables compares), and every
        /// enum value one of the declaration's options, as the overlay requires of its saved values.
        /// A declaration listing no options takes any value. A snapshot keeps no record around its
        /// values, so a map's key and value types are read off its entries, and an empty map fits.
        /// </summary>
        private static bool SavedValueFits(StoryFlowVariant saved, StoryFlowVariable declaration)
        {
            if (saved == null || declaration == null) { return false; }
            if (declaration.Type == StoryFlowVariableType.Map)
            {
                if (saved.Type != StoryFlowVariableType.Map) { return false; }
                if (saved.MapValue == null) { return true; }
                foreach (var entry in saved.MapValue)
                {
                    if (entry?.Key == null || entry.Value == null) { return false; }
                    if (entry.Key.Type != declaration.KeyType || entry.Value.Type != declaration.ValueType) { return false; }
                    if (declaration.KeyType == StoryFlowVariableType.Enum && !IsEnumOption(entry.Key.GetEnum(), declaration.KeyEnumValues)) { return false; }
                    if (declaration.ValueType == StoryFlowVariableType.Enum && !IsEnumOption(entry.Value.GetEnum(), declaration.ValueEnumValues)) { return false; }
                }
                return true;
            }
            if (saved.Type != declaration.Type || (saved.ArrayValue != null) != declaration.IsArray) { return false; }
            if (declaration.Type != StoryFlowVariableType.Enum) { return true; }
            if (declaration.IsArray)
            {
                foreach (var element in saved.ArrayValue)
                {
                    if (element == null || !IsEnumOption(element.GetEnum(), declaration.EnumValues)) { return false; }
                }
                return true;
            }
            return IsEnumOption(saved.GetEnum(), declaration.EnumValues);
        }

        private static bool IsEnumOption(string value, List<string> options) =>
            options == null || options.Count == 0 || options.Contains(value);

        /// <summary>
        /// REPLACES the .sfd session overlay with the saved table (contract §7). Clears FIRST
        /// and unconditionally, so an absent or malformed key restores seed state — which is
        /// exactly the state such a save was made in. Merging instead would let the pre-load
        /// session's writes survive into the loaded game; the once-only options above are the
        /// same shape and the precedent for it, while every other section of a snapshot merges.
        ///
        /// Unknown assets and variables are dropped. Each remaining bare slot must match its
        /// current rootmost declaration before conversion; an incompatible scalar, array or
        /// map is discarded whole so the current inherited/default value becomes visible.
        /// </summary>
        private void ApplyDataAssetValues(Dictionary<string, Dictionary<string, JToken>> table)
        {
            StoryFlowDataAssetStore.ResetOverlay(DataAssetOverlay);
            if (table == null) { return; }

            foreach (var assetEntry in table)
            {
                if (!StoryFlowDataAssetStore.HasAsset(DataAssetSeed, assetEntry.Key))
                {
                    // WARNING, where the per-variable drop below is quiet: a whole asset gone
                    // means the save outlived the .sfd, which is a project-shape change worth
                    // surfacing, and it can fire at most once per saved asset. The variable
                    // drop is one line per stale entry and is the expected residue of any
                    // variable rename. Deliberately not the write path's wording either — a
                    // load-time drop and a script write to a dead reference are different
                    // problems with different fixes.
                    Debug.LogWarning($"[StoryFlow] Save load dropped Data Asset \"{assetEntry.Key}\" - " +
                                     "no such asset in this project.");
                    continue;
                }

                Dictionary<string, StoryFlowVariant> values = null;
                foreach (var valueEntry in assetEntry.Value)
                {
                    var declaration = StoryFlowDataAssetStore.FindDeclaration(
                        DataAssetSeed, assetEntry.Key, valueEntry.Key);
                    if (declaration == null)
                    {
                        Debug.Log($"[StoryFlow] Save load dropped Data Asset value " +
                                  $"\"{assetEntry.Key}.{valueEntry.Key}\" - the chain no longer declares it.");
                        continue;
                    }

                    var restored = StoryFlowStateSerializer.BareValueFromJson(valueEntry.Value, declaration);
                    if (restored == null) continue;
                    if (values == null) { values = new Dictionary<string, StoryFlowVariant>(); }
                    values[valueEntry.Key] = restored;
                }

                // An asset whose every entry was dropped leaves NO entry behind: an empty inner
                // table would ride every subsequent save carrying nothing.
                if (values != null) { DataAssetOverlay[assetEntry.Key] = values; }
            }
        }

        /// <summary>
        /// Saves the current global state (variables, characters, once-only options)
        /// to the specified save slot. Returns true if the save succeeded, false otherwise.
        /// </summary>
        public bool SaveToSlot(string slotName)
        {
            if (string.IsNullOrEmpty(slotName))
            {
                Debug.LogWarning("[StoryFlow] SaveToSlot called with null or empty slot name.");
                return false;
            }

            try
            {
                StoryFlowSaveHelpers.Save(slotName, GlobalVariables, RuntimeCharacters, UsedOnceOnlyOptions,
                    DataAssetSeed, DataAssetOverlay);
                Debug.Log($"[StoryFlow] State saved to slot \"{slotName}\".");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[StoryFlow] Save failed: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// Loads global state from the specified save slot.
        /// Returns true if the load was successful, false otherwise.
        /// Loading while dialogue is active is not allowed.
        /// </summary>
        public bool LoadFromSlot(string slotName)
        {
            if (string.IsNullOrEmpty(slotName))
            {
                Debug.LogWarning("[StoryFlow] LoadFromSlot called with null or empty slot name.");
                return false;
            }

            if (_activeDialogueCount > 0)
            {
                Debug.LogError("[StoryFlow] Cannot load save while dialogue is active. " +
                               "Stop all dialogues before loading.");
                return false;
            }

            var snapshot = StoryFlowSaveHelpers.Load(slotName);
            if (snapshot == null)
            {
                Debug.LogWarning($"[StoryFlow] Save slot \"{slotName}\" not found or could not be loaded.");
                return false;
            }

            ApplySnapshot(snapshot);
            Debug.Log($"[StoryFlow] State loaded from slot \"{slotName}\".");
            return true;
        }

        /// <summary>Returns true if a save exists at the specified slot.</summary>
        public bool DoesSaveExist(string slotName)
        {
            return StoryFlowSaveHelpers.Exists(slotName);
        }

        /// <summary>Deletes the save at the specified slot, if it exists.</summary>
        public void DeleteSave(string slotName)
        {
            StoryFlowSaveHelpers.Delete(slotName);
        }

        // =====================================================================
        // Reset
        // =====================================================================

        /// <summary>
        /// Re-initializes global variables from the project asset, discarding all runtime changes.
        /// </summary>
        public void ResetGlobalVariables()
        {
            using var mutation = BeginHostMutation();
            if (Project == null)
            {
                Debug.LogWarning("[StoryFlow] Cannot reset global variables: no project assigned.");
                return;
            }

            DeepCopyGlobalVariables();
            NotifySharedStateChanged();
            Debug.Log("[StoryFlow] Global variables reset to project defaults.");
        }

        /// <summary>
        /// Re-initializes runtime characters from the project asset, discarding all runtime changes.
        /// </summary>
        public void ResetRuntimeCharacters()
        {
            using var mutation = BeginHostMutation();
            if (Project == null)
            {
                Debug.LogWarning("[StoryFlow] Cannot reset runtime characters: no project assigned.");
                return;
            }

            DeepCopyRuntimeCharacters();
            NotifySharedStateChanged();
            Debug.Log("[StoryFlow] Runtime characters reset to project defaults.");
        }

        /// <summary>
        /// Resets all shared state: global variables, runtime characters, and once-only options.
        /// </summary>
        public void ResetAllState()
        {
            using var mutation = BeginHostMutation();
            if (Project == null)
            {
                Debug.LogWarning("[StoryFlow] Cannot reset state: no project assigned.");
                return;
            }

            DeepCopyGlobalVariables();
            DeepCopyRuntimeCharacters();
            BuildDataAssetSeed();
            // The active language deliberately SURVIVES, for the reason it survives a save load
            // (spec §9): it is a player SETTING, not session state.
            UsedOnceOnlyOptions.Clear();
            Debug.Log("[StoryFlow] All shared state reset to project defaults.");
        }

        // =====================================================================
        // Dialogue Tracking
        // =====================================================================

        /// <summary>Called by StoryFlowComponent when a dialogue session starts.</summary>
        public void NotifyDialogueStarted()
        {
            _activeDialogueCount++;
            if (_activeDialogueCount > 1) InvalidateRollback("multipleSessions");
        }

        /// <summary>Called by StoryFlowComponent when a dialogue session ends.</summary>
        public void NotifyDialogueEnded()
        {
            _activeDialogueCount = Mathf.Max(0, _activeDialogueCount - 1);
        }

        /// <summary>Returns true if any StoryFlowComponent currently has an active dialogue.</summary>
        public bool IsDialogueActive()
        {
            return _activeDialogueCount > 0;
        }
    }
}
