using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using StoryFlow.Editor;
using StoryFlow.Execution;
using UnityEditor;

namespace StoryFlow.Tests
{
    // The dialogue log against StoryFlow Editor's contract, dialogue-log-v1: the log's own rules (scenarios.json),
    // the log of each exported case at every state (expected-traces.json) and the component's hooks no trace reaches.
    internal static partial class Program
    {
        private static void RunDialogueLogTests()
        {
            foreach (JObject scenario in JArray.Parse(File.ReadAllText(LogFixture("scenarios.json"))))
                Run("Dialogue log scenario: " + scenario["name"], () => RunLogScenario(scenario));
            foreach (string name in JObject.Parse(File.ReadAllText(LogFixture("manifest.json")))["cases"])
                Run("Dialogue log traces/" + name, () => RunLogTrace(name, true));
            foreach (var name in new[] { "revisit", "blocks", "set-return", "dead-end", "no-wire-reply" })
                Run("Dialogue log traces/" + name + " without rollback", () => RunLogTrace(name, false));
            Run("Dialogue log: an OnDialogueUpdated listener reads the new line", LogUpdatedListener);
            Run("Dialogue log: a refused Back leaves the log", LogRefusedBack);
            Run("Dialogue log: a failed Back leaves the log", LogFailedBack);
            Run("Dialogue log: the end keeps the log and the next start clears it", LogEndAndNextStart);
            Run("Dialogue log: the cap keeps the newest 200 entries", LogCap);
            Run("Dialogue log: an observer that stops the dialogue", LogObserverStops);
            Run("Dialogue log: a start refused for want of a project", LogRefusedStart);
            Run("Dialogue log: a host scalar write leaves the entry", LogHostScalarWrite);
            // Hooks no trace reaches
            Run("Dialogue log: a host array write repaints the line and its entry follows", LogHostArrayWrite);
            Run("Dialogue log: a block with no authored text stays out of the log", LogBlockWithoutAuthoredText);
            Run("Dialogue log: an advance into a Set node with no output enters the line again", LogAdvanceSetReturn);
            foreach (var type in new[] { "playAudio", "setBackgroundImage" })
                Run("Dialogue log: a choice into " + type + " with no output leaves the line", () => LogNoSetReturn(type));
            Run("Dialogue log: an input's change walks back to its line and its entry follows it", LogInputChange);
            Run("Dialogue log: an input's change wired to another line enters that line", LogInputChangeToLine);
            Run("Dialogue log: observers are isolated and never nested", LogObserverIsolation);
            Run("Dialogue log: a walk inside a walk raises one change, after the outer one", LogNestedWalk);
            Run("Dialogue log: OnDestroy drops its observers", LogOnDestroy);
        }

        private static string LogFixture(params string[] path) =>
            Path.Combine(new[] { AppContext.BaseDirectory, "Fixtures", "dialogue-log-v1" }.Concat(path).ToArray());

        // ---------------------------------------------------------------------
        // Describing entries, so a failure prints the whole log
        // ---------------------------------------------------------------------

        private static string Quote(string text) => text == null ? "null" : JsonConvert.ToString(text);

        private static string DescribeEntry(long seq, string kind, string nodeId, string speaker, string text, IEnumerable<string> blocks) =>
            $"#{seq} {kind} node={Quote(nodeId)} speaker={Quote(speaker)} text={Quote(text)} blocks=[{string.Join(", ", blocks.Select(Quote))}]";

        private static string DescribeLog(IEnumerable<StoryFlowDialogueLogEntry> entries) => string.Join("\n", entries.Select(entry =>
            DescribeEntry(entry.Sequence, entry.Kind == StoryFlowDialogueLogEntryKind.Line ? "line" : "reply", entry.NodeId, entry.Speaker, entry.Text, entry.Blocks)));

        // A reply in the fixture carries only its seq and text: no node, speaker or blocks.
        private static string DescribeExpected(JArray entries) => string.Join("\n", entries.Select(entry => (string)entry["kind"] == "line"
            ? DescribeEntry((long)entry["seq"], "line", (string)entry["nodeId"], (string)entry["speaker"], (string)entry["text"], entry["blocks"].Select(block => (string)block))
            : DescribeEntry((long)entry["seq"], "reply", null, "", (string)entry["text"], Enumerable.Empty<string>())));

        private static string LogLine(long seq, string nodeId, string text = null, params string[] blocks) =>
            DescribeEntry(seq, "line", nodeId, "", text ?? nodeId, blocks);

        private static string LogReply(long seq, string text) => DescribeEntry(seq, "reply", null, "", text, Enumerable.Empty<string>());

        private static string LogOf(params string[] entries) => string.Join("\n", entries);

        // ---------------------------------------------------------------------
        // The log's own rules
        // ---------------------------------------------------------------------

        private static void RunLogScenario(JObject scenario)
        {
            var name = (string)scenario["name"];
            int changes = 0, expects = 0;
            var log = new StoryFlowDialogueLog((int)scenario["limit"], () => changes++);
            var marks = new Dictionary<string, StoryFlowDialogueLogMark>();
            foreach (var op in scenario["ops"])
            {
                switch ((string)op["op"])
                {
                    case "enter": log.Enter(); break;
                    case "leave": log.Leave(); break;
                    case "clear": log.Clear(); break;
                    case "reply": log.Reply((string)op["text"]); break;
                    case "mark": marks[(string)op["as"]] = log.Mark(); break;
                    case "restore": log.Restore(marks[(string)op["mark"]]); break;
                    case "present":
                        var line = op["line"];
                        log.Present((string)line["nodeId"], (string)line["speaker"], (string)line["text"], line["blocks"].Select(block => (string)block).ToList());
                        break;
                    case "expect":
                        expects++;
                        var label = $"{name}, expect {expects}";
                        AssertEqual(DescribeExpected((JArray)op["entries"]), DescribeLog(log.Entries()), label + ": the entries");
                        var mark = log.Mark();
                        AssertEqual((long)op["mark"]["seq"], mark.Sequence, label + ": the mark's seq");
                        AssertEqual(op["mark"]["live"].Type == JTokenType.Null ? (long?)null : (long)op["mark"]["live"], mark.Live, label + ": the mark's live entry");
                        AssertEqual(mark.Live.HasValue, log.FollowsLine, label + ": FollowsLine");
                        AssertEqual((int)op["changes"], changes, label + ": the changes since the last expect");
                        changes = 0;
                        break;
                    default: AssertTrue(false, name + ": knows the op " + op["op"]); break;
                }
            }
            AssertTrue(expects > 0, name + ": the scenario expects");
        }

        // ---------------------------------------------------------------------
        // The exported cases
        // ---------------------------------------------------------------------

        /// <summary>
        /// Imports a copy of the case's export, lets <paramref name="edit"/> change the copy first and
        /// <paramref name="beforeStart"/> set the component up, then starts the startup script.
        /// </summary>
        private static void WithLogFixture(string name, Action<StoryFlowComponent, StoryFlowProjectAsset> test,
            Action<string> edit = null, Action<StoryFlowComponent, StoryFlowProjectAsset> beforeStart = null)
        {
            var cwd = Directory.GetCurrentDirectory();
            var root = Path.Combine(Path.GetTempPath(), "storyflow-log-tests-" + Guid.NewGuid().ToString("N"));
            var source = LogFixture(name);
            Directory.CreateDirectory(Path.Combine(root, "Assets"));
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(root, "build", Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(file, destination);
            }
            StoryFlowComponent component = null;
            try
            {
                edit?.Invoke(Path.Combine(root, "build"));
                Directory.SetCurrentDirectory(root); EditorStubs.Reset();
                var project = StoryFlowImporter.ImportProject(Path.Combine(root, "build"), "Assets/DialogueLog", out var report);
                AssertTrue(project != null && !report.HasFailures, name + ": the export imports");
                SetManagerProject(project);
                component = new StoryFlowComponent { UIStyle = BuiltInUIStyle.None, TraceEnabled = false };
                beforeStart?.Invoke(component, project);
                component.StartDialogue(); test(component, project);
            }
            finally { component?.StopDialogue(); ClearManager(); Directory.SetCurrentDirectory(cwd); TryDeleteDirectory(root); }
        }

        private static JArray LogTrace(string name) =>
            (JArray)JObject.Parse(File.ReadAllText(LogFixture("expected-traces.json")))[name];

        // Each op of the trace, and at each assert the line on screen and the whole log, seq included. The start and
        // every op raise OnDialogueLogChanged once when they change the log and never when they don't.
        private static void RunLogTrace(string name, bool rollback)
        {
            int changes = 0;
            WithLogFixture(name, (component, project) =>
            {
                AssertEqual(rollback, Controller(component) != null, name + ": rollback is " + (rollback ? "on" : "off"));
                AssertEqual(1, changes, name + ": the start raises one change");
                int asserts = 0, ops = 0;
                foreach (var op in LogTrace(name))
                {
                    var kind = (string)op["op"];
                    if (kind == "assert")
                    {
                        asserts++;
                        var label = $"{name}, assert {asserts}";
                        AssertEqual((string)op["node"], component.GetCurrentDialogue()?.NodeId, label + ": the line on screen");
                        AssertEqual(DescribeExpected((JArray)op["log"]), DescribeLog(component.DialogueLog), label + ": the log");
                        continue;
                    }
                    ops++;
                    var before = DescribeLog(component.DialogueLog);
                    changes = 0;
                    switch (kind)
                    {
                        case "choose": component.SelectOption((string)op["option"]); break;
                        case "advance": component.AdvanceDialogue(); break;
                        case "back": AssertTrue(component.GoBack().Ok, name + ": Back succeeds"); break;
                        default: AssertTrue(false, name + ": knows the op " + kind); break;
                    }
                    AssertEqual(before == DescribeLog(component.DialogueLog) ? 0 : 1, changes, $"{name}, op {ops} ({kind}): the changes raised");
                }
                AssertTrue(asserts > 0, name + ": the trace asserts");
            }, beforeStart: (component, project) =>
            {
                if (!rollback) project.DialogueRollback.Enabled = false;
                component.OnDialogueLogChanged += () => changes++;
            });
        }

        private static void LogUpdatedListener()
        {
            var seen = new List<string>();
            WithLogFixture("back-trim", (component, project) =>
            {
                component.AdvanceDialogue();
                AssertEqual(LogOf("A: " + LogLine(1, "A"), "B: " + LogOf(LogLine(1, "A"), LogLine(2, "B"))), LogOf(seen.ToArray()),
                    "an OnDialogueUpdated listener reads the log with its line in it");
            }, beforeStart: (component, project) => component.OnDialogueUpdated += state => seen.Add(state.NodeId + ": " + DescribeLog(component.DialogueLog)));
        }

        private static void LogRefusedBack()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                AssertEqual(false, component.GoBack().Ok, "Back on the first line is refused");
                AssertEqual(0, changes, "a refused Back raises no change");
                AssertEqual(LogLine(1, "A"), DescribeLog(component.DialogueLog), "a refused Back leaves the log as it was");
            });
        }

        private static void LogFailedBack()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                component.AdvanceDialogue();
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                StoryFlowManager.CommitFault = () => { StoryFlowManager.CommitFault = null; throw new InvalidOperationException("injected commit failure"); };
                try { AssertEqual(false, component.GoBack().Ok, "a Back whose commit fails is refused"); }
                finally { StoryFlowManager.CommitFault = null; }
                AssertEqual(0, changes, "a failed Back raises no change");
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B")), DescribeLog(component.DialogueLog), "a failed Back leaves the log as it was");
                component.AdvanceDialogue();
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B"), LogLine(3, "C")), DescribeLog(component.DialogueLog), "the log goes on after a failed Back");
                AssertEqual(1, changes, "the advance after it raises one change");
            });
        }

        private static void LogEndAndNextStart()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                component.AdvanceDialogue();
                var ended = new List<string>();
                var changes = new List<string>();
                var started = new List<string>();
                component.OnDialogueEnded += () => ended.Add(DescribeLog(component.DialogueLog));
                component.OnDialogueLogChanged += () => changes.Add(DescribeLog(component.DialogueLog));
                component.StopDialogue();
                var last = LogOf(LogLine(1, "A"), LogLine(2, "B"));
                AssertEqual(last, LogOf(ended.ToArray()), "OnDialogueEnded's listeners read the log");
                AssertEqual(last, DescribeLog(component.DialogueLog), "the log is readable after the end");
                AssertEqual(0, changes.Count, "the end changes nothing in the log");
                component.OnDialogueStarted += () => started.Add(DescribeLog(component.DialogueLog));
                component.StartDialogue();
                AssertEqual(1, changes.Count, "the next start raises one change");
                AssertEqual(LogLine(1, "A"), changes.FirstOrDefault(), "the next start clears the log, then its first line enters");
                AssertEqual("", started.FirstOrDefault(), "the next start clears the log before OnDialogueStarted");
            });
        }

        private static void LogCap()
        {
            WithLogFixture("revisit", (component, project) =>
            {
                // Each Again adds its reply and A again: 1 + 110 x 2 = 221 entries.
                for (int i = 0; i < 110; i++) component.SelectOption("again");
                var entries = component.DialogueLog;
                AssertEqual(200, entries.Count, "the log keeps 200 entries");
                AssertEqual(LogReply(22, "Again"), DescribeLog(entries.Take(1)), "the oldest kept is the 22nd");
                AssertEqual(LogLine(221, "A"), DescribeLog(entries.Skip(199)), "the newest is the 221st");
                // History keeps the last 101 lines, back to A at seq 21, whose entry the cap dropped.
                int backs = 0;
                while (component.CanGoBack() && component.GoBack().Ok) backs++;
                AssertEqual(100, backs, "Back reaches the oldest line history keeps");
                AssertEqual("A", component.GetCurrentDialogue().NodeId, "the oldest line is A");
                AssertEqual(LogLine(222, "A"), DescribeLog(component.DialogueLog), "a restored line whose entry the cap dropped enters anew, with the next seq");
            });
        }

        private static void LogObserverStops()
        {
            var errors = new List<object>();
            Action<object> onError = error => errors.Add(error);
            UnityEngine.Debug.OnError += onError;
            try
            {
                WithLogFixture("back-trim", (component, project) =>
                {
                    int changes = 0;
                    component.OnDialogueLogChanged += () => { changes++; component.StopDialogue(); };
                    component.AdvanceDialogue();
                    AssertEqual(false, component.IsDialogueActive(), "the observer's stop ends the dialogue");
                    AssertEqual(1, changes, "nothing more is raised");
                    AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B")), DescribeLog(component.DialogueLog), "the log keeps the line the advance showed");
                });
            }
            finally { UnityEngine.Debug.OnError -= onError; }
            AssertEqual("", string.Join("\n", errors), "no exception");
        }

        private static void LogRefusedStart()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                component.AdvanceDialogue();
                component.StopDialogue();
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                ClearManager();
                component.StartDialogue();
                component.StartDialogue(project.StartupScript);
                AssertEqual(false, component.IsDialogueActive(), "no project, no dialogue");
                AssertEqual(0, changes, "a refused start raises no change");
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B")), DescribeLog(component.DialogueLog), "a refused start keeps the log");
            });
        }

        // Unity repaints no line for a host scalar write, so the entry keeps what the line shows (U2).
        private static void LogHostScalarWrite()
        {
            WithLogFixture("follows", (component, project) =>
            {
                AssertEqual(LogLine(1, "A", "Gold: 5"), DescribeLog(component.DialogueLog), "the line shows gold");
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                component.SetIntVariable("gold", 7, true);
                AssertEqual(7, component.GetIntVariable("gold", true), "the write lands");
                AssertEqual("Gold: 5", component.GetCurrentDialogue().Text, "the line is not repainted");
                AssertEqual(LogLine(1, "A", "Gold: 5"), DescribeLog(component.DialogueLog), "the entry keeps what the line shows");
                AssertEqual(0, changes, "a host scalar write raises no change");
            });
        }

        // ---------------------------------------------------------------------
        // Hooks no trace reaches
        // ---------------------------------------------------------------------

        private static void EditJson(string file, Action<JObject> edit)
        {
            var json = JObject.Parse(File.ReadAllText(file));
            edit(json);
            File.WriteAllText(file, json.ToString());
        }

        private static void AddGlobal(string build, string id, string name, string type, JToken value, bool isArray = false) =>
            EditJson(Path.Combine(build, "global-variables.json"), json =>
            {
                var variable = new JObject { ["id"] = id, ["name"] = name, ["type"] = type, ["value"] = value };
                if (isArray) variable["isArray"] = true;
                json["variables"][id] = variable;
            });

        // A host array write repaints the line (RefreshCurrentDialogueAfterArraySet): the live entry follows it in place.
        private static void LogHostArrayWrite()
        {
            WithLogFixture("follows", (component, project) =>
            {
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                component.SetIntVariable("gold", 7, true);
                component.SetIntArrayVariable("scores", new List<int> { 1 }, true);
                AssertEqual("Gold: 7", component.GetCurrentDialogue().Text, "the array write repaints the line");
                AssertEqual(LogLine(1, "A", "Gold: 7"), DescribeLog(component.DialogueLog), "the live entry follows the repainted line in place");
                AssertEqual(1, changes, "the repaint raises one change");
            }, edit: build => AddGlobal(build, "var_scores", "scores", "integer", new JArray(), true));
        }

        // K2: a text block with no authored text stays on the line's state but out of the log, as StoryFlow Editor's Play
        // leaves it out. One with authored text is logged as shown, even when it shows nothing. Back keeps the entry.
        private static void LogBlockWithoutAuthoredText()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                string ShownBlocks() => string.Join("|", component.GetCurrentDialogue().TextBlocks.Select(block => Quote(block.Text)));
                var logged = LogLine(1, "A", "A", "", "Written");
                AssertEqual("\"\"|\"\"|\"Written\"", ShownBlocks(), "the line's state keeps a block with no authored text");
                AssertEqual(logged, DescribeLog(component.DialogueLog), "the log leaves out a block with no authored text and keeps one that shows nothing");
                component.AdvanceDialogue();
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                AssertTrue(component.GoBack().Ok, "Back to the line succeeds");
                AssertEqual("\"\"|\"\"|\"Written\"", ShownBlocks(), "the restored line's state keeps the block with no authored text");
                AssertEqual(logged, DescribeLog(component.DialogueLog), "Back leaves the restored line's entry as it was logged");
                AssertEqual(1, changes, "Back raises one change, for the entry it drops");
            }, edit: build =>
            {
                AddGlobal(build, "var_note", "note", "string", "");
                EditJson(Path.Combine(build, "main.json"), json =>
                {
                    json["nodes"]["A"]["textBlocks"] = new JArray(
                        new JObject { ["id"] = "unwritten", ["text"] = "" },
                        new JObject { ["id"] = "blank", ["text"] = "blank" },
                        new JObject { ["id"] = "written", ["text"] = "written" });
                    json["strings"]["en"]["blank"] = "{note}";
                    json["strings"]["en"]["written"] = "Written";
                });
            });
        }

        // An advance takes the header's wire off the line. When it leads to a Set node with no output, the story comes
        // back to the line and the log enters it again, as a choice's does in the set-return case.
        private static void LogAdvanceSetReturn()
        {
            WithLogFixture("set-return", (component, project) =>
            {
                component.AdvanceDialogue();
                AssertEqual("A", component.GetCurrentDialogue().NodeId, "the story comes back to A");
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "A")), DescribeLog(component.DialogueLog), "an advance that comes back to its line adds the line again");
            }, edit: build => EditJson(Path.Combine(build, "main.json"), json =>
            {
                json["nodes"]["A"]["choices"] = new JArray();
                var wire = (JObject)json["connections"].First(connection => (string)connection["target"] == "setX");
                wire["id"] = "A--setX-0";
                wire["sourceHandle"] = "source-A-";
            }));
        }

        // Only StoryFlow Editor's Set nodes go back to the line they came from (U3). Unity walks back to the line after
        // its other nodes too, as a re-render: the log keeps the reply and enters nothing.
        private static void LogNoSetReturn(string type)
        {
            WithLogFixture("set-return", (component, project) =>
            {
                component.SelectOption("set");
                AssertEqual("A", component.GetCurrentDialogue().NodeId, "A stays on screen");
                AssertEqual(LogOf(LogLine(1, "A"), LogReply(2, "Set")), DescribeLog(component.DialogueLog), "the log keeps the reply and enters A no more");
            }, edit: build => EditJson(Path.Combine(build, "main.json"), json => json["nodes"]["setX"] = new JObject { ["type"] = type, ["id"] = "setX" }));
        }

        // Unity's input options, which StoryFlow Editor's Play has no counterpart for: a change walks the option's wire,
        // here into a Set node with no output, and back to the line, which never left the screen. Its entry follows it.
        private static void LogInputChange()
        {
            WithLogFixture("set-return", (component, project) =>
            {
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                component.InputChanged("set", "typed");
                AssertEqual(true, component.GetBoolVariable("X", true), "the change walks through the Set node");
                AssertEqual("A", component.GetCurrentDialogue().NodeId, "the walk comes back to A");
                AssertEqual(LogLine(1, "A"), DescribeLog(component.DialogueLog), "the line's entry follows it and nothing enters");
                AssertEqual(0, changes, "the change raises nothing");
            }, edit: build => EditJson(Path.Combine(build, "main.json"), json => json["nodes"]["A"]["choices"][0]["inputType"] = "string"));
        }

        // The change's walk reaches the line by no wire the runtime marks as an entry, yet it is another line than the one
        // on screen: the log enters it.
        private static void LogInputChangeToLine()
        {
            WithLogFixture("set-return", (component, project) =>
            {
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                component.InputChanged("set", "typed");
                AssertEqual("B", component.GetCurrentDialogue().NodeId, "the change walks to B");
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B")), DescribeLog(component.DialogueLog), "the log enters B");
                AssertEqual(1, changes, "the change raises one change");
            }, edit: build => EditJson(Path.Combine(build, "main.json"), json =>
            {
                json["nodes"]["A"]["choices"][0]["inputType"] = "string";
                json["nodes"]["B"] = new JObject { ["type"] = "dialogue", ["id"] = "B", ["text"] = "B.text", ["choices"] = new JArray() };
                json["strings"]["en"]["B.text"] = "B";
                var wire = (JObject)json["connections"].First(connection => (string)connection["target"] == "setX");
                wire["id"] = "A-set-B-0";
                wire["target"] = "B";
                wire["targetHandle"] = "target-B-0";
            }));
        }

        // One observer that throws stops none of the others, and a change made during a publish is raised after it,
        // never inside it.
        private static void LogObserverIsolation()
        {
            var errors = new List<object>();
            Action<object> onError = error => errors.Add(error);
            UnityEngine.Debug.OnError += onError;
            try
            {
                WithLogFixture("back-trim", (component, project) =>
                {
                    int depth = 0, deepest = 0;
                    bool advanced = false;
                    var seen = new List<string>();
                    component.OnDialogueLogChanged += () =>
                    {
                        deepest = Math.Max(deepest, ++depth);
                        try { if (!advanced) { advanced = true; component.AdvanceDialogue(); } }
                        finally { depth--; }
                    };
                    component.OnDialogueLogChanged += () => throw new InvalidOperationException("observer fault");
                    component.OnDialogueLogChanged += () => seen.Add(DescribeLog(component.DialogueLog));
                    component.AdvanceDialogue();
                    var all = LogOf(LogLine(1, "A"), LogLine(2, "B"), LogLine(3, "C"));
                    AssertEqual(1, deepest, "no publish runs inside another");
                    AssertEqual(LogOf(all, all), string.Join("\n", seen), "the change made during the publish is raised once, after it");
                    AssertEqual("C", component.GetCurrentDialogue().NodeId, "the observer's advance went through");
                });
            }
            finally { UnityEngine.Debug.OnError -= onError; }
            AssertEqual(2, errors.Count(error => error is InvalidOperationException fault && fault.Message == "observer fault"), "each throw is logged");
        }

        // An OnDialogueUpdated listener that advances walks on inside the walk that showed the line (K3): the change is
        // raised once, when the outer walk is over.
        private static void LogNestedWalk()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                int updating = 0;
                var raised = new List<string>();
                component.OnDialogueUpdated += state =>
                {
                    updating++;
                    try { if (state.NodeId == "B") component.AdvanceDialogue(); }
                    finally { updating--; }
                };
                component.OnDialogueLogChanged += () => raised.Add((updating > 0 ? "during a walk: " : "") + DescribeLog(component.DialogueLog));
                component.AdvanceDialogue();
                AssertEqual("C", component.GetCurrentDialogue().NodeId, "the listener's advance went through");
                AssertEqual(LogOf(LogLine(1, "A"), LogLine(2, "B"), LogLine(3, "C")), string.Join("\n", raised), "one change, raised after the outer walk");
            });
        }

        private static void LogOnDestroy()
        {
            WithLogFixture("back-trim", (component, project) =>
            {
                int changes = 0;
                component.OnDialogueLogChanged += () => changes++;
                typeof(StoryFlowComponent).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);
                AssertTrue(typeof(StoryFlowComponent).GetField("OnDialogueLogChanged", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component) == null,
                    "OnDestroy drops OnDialogueLogChanged's observers");
                component.StartDialogue();
                AssertEqual(0, changes, "a change after OnDestroy reaches no observer");
            });
        }
    }
}
