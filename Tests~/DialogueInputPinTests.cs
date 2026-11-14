using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using UnityEngine;

namespace StoryFlow.Tests
{
    // The Dialogue node's Image, Audio and Character input pins against the StoryFlow Editor runtime, which is the
    // reference: the wired value if the pin is connected, else the value picked in the node, evaluated when the line is
    // entered by a wire and kept when the same line is shown again. Its Image, Audio and Character outputs give what the
    // line showed. Also Play Audio's audio output and a map wired into a Run Script parameter.
    internal static partial class Program
    {
        private static void RunDialogueInputPinTests()
        {
            foreach (string speaker in new[] { "characters\\\\bob.sfc", "da_bob0001" })
                Run("A line speaks as the character wired into its Character pin from a global variable holding " + speaker,
                    () => DialoguePinsWired(speaker));
            Run("A line with nothing wired into its pins shows what was picked in the node", DialoguePinsPicked);
            Run("A line shown again after an option keeps the values its pins gave when it was entered", DialoguePinsKeptOnRerender);
            Run("A line's Image, Audio and Character outputs give what the line showed", DialoguePinsOutputs);
            Run("Play Audio's audio output gives the audio it plays", DialoguePlayAudioOutput);
            Run("A map wired into a Run Script parameter reaches the called script", DialogueRunScriptMapParameter);
        }

        private static readonly Sprite PinPickedImage = new Sprite { name = "picked" }, PinWiredImage = new Sprite { name = "wired" };

        // main: Start -> A -> L. L speaks "{Character.Name} speaks" with Alice, img/picked.png and aud/picked.wav picked.
        // Wired (when `wired`): Character from the global Speaker, Image from the local Pic, Audio from the local Voice.
        // L's Next -> Set Character(ShownChar = L's Character) -> Set Image(ShownImg = L's Image) -> Set Audio(ShownAud = L's
        // Audio) -> B. L's Stay -> Set Int with nothing after it, which shows L again.
        private static Dictionary<string, JObject> DialoguePinStory(bool wired, string speaker = "characters\\\\bob.sfc")
        {
            var nodes = @"[{'id':'A','type':'dialogue','choices':[]},
                {'id':'L','type':'dialogue','text':'L.text','character':'characters\\alice.sfc','characterRefId':'da_alice0001',
                    'image':'img/picked.png','audio':'aud/picked.wav','choices':[{'id':'next','text':'next'},{'id':'stay','text':'stay'}]},
                {'id':'B','type':'dialogue','choices':[]},
                {'id':'speaker','type':'getCharacter','variable':'speaker','isGlobal':true},
                {'id':'pic','type':'getImage','variable':'pic'},{'id':'voice','type':'getAudio','variable':'voice'},
                {'id':'setChar','type':'setCharacter','variable':'shownChar'},{'id':'setImg','type':'setImage','variable':'shownImg'},
                {'id':'setAud','type':'setAudio','variable':'shownAud'},{'id':'stay','type':'setInt','variable':'n','value':1}]";
            var edges = new List<JObject> { RegressionEdge("0", "A"), RegressionEdge("A", "L"), RegressionEdge("L", "setChar", "next"),
                RegressionEdge("L", "stay", "stay"), RegressionEdge("setChar", "setImg", "1"), RegressionEdge("setImg", "setAud", "1"),
                RegressionEdge("setAud", "B", "1"),
                RegressionEdge("L", "setChar", "character-character-out", "character-"), RegressionEdge("L", "setImg", "image-image-out", "image-"),
                RegressionEdge("L", "setAud", "audio-audio-out", "audio-") };
            if (wired)
                edges.AddRange(new[] { RegressionEdge("speaker", "L", "character-", "character-character-ref"),
                    RegressionEdge("pic", "L", "image-", "image-image-ref"), RegressionEdge("voice", "L", "audio-", "audio-audio-ref") });
            var main = LoopScript(nodes, edges, @"[{'id':'pic','name':'Pic','type':'image','value':'img/wired.png'},
                {'id':'voice','name':'Voice','type':'audio','value':'aud/wired.wav'},{'id':'n','name':'N','type':'integer','value':0},
                {'id':'shownChar','name':'ShownChar','type':'character','value':''},{'id':'shownImg','name':'ShownImg','type':'image','value':''},
                {'id':'shownAud','name':'ShownAud','type':'audio','value':''}]");
            main["strings"]["en"]["L.text"] = "{Character.Name} speaks";
            return new Dictionary<string, JObject> {
                ["main.json"] = main,
                ["global-variables.json"] = JObject.Parse("{'variables':{'speaker':{'id':'speaker','name':'Speaker','type':'character','value':'" + speaker +
                    "'}},'strings':{'en':{}},'assets':{}}"),
                ["characters.json"] = JObject.Parse(@"{'characters':{'characters\\alice.sfc':{'name':'Alice','image':'','variables':{}},
                    'characters\\bob.sfc':{'name':'Bob','image':'','variables':{}},'characters\\carol.sfc':{'name':'Carol','image':'','variables':{}}},
                    'strings':{'en':{}},'assets':{}}"),
                ["character-index.json"] = JObject.Parse(@"{'schemaVersion':'1','characters':{'da_alice0001':'characters\\alice.sfc',
                    'da_bob0001':'characters\\bob.sfc','da_carol0001':'characters\\carol.sfc'}}") };
        }

        // From line A: makes the two image keys resolvable, then advances to L. The audio keys stay unresolved: the test
        // stubs give a component no GameObject to play a clip on, so the Audio output shows which audio the line took.
        private static void DialoguePinsEnterL(StoryFlowComponent c)
        {
            AssertEqual("A", c.GetCurrentDialogue()?.NodeId, "the walk starts on A");
            var assets = c.GetContext().CurrentScript.ResolvedAssets;
            assets["img/picked.png"] = PinPickedImage; assets["img/wired.png"] = PinWiredImage;
            c.AdvanceDialogue();
            AssertEqual("L", c.GetCurrentDialogue()?.NodeId, "the walk reaches L");
        }

        private static string DialoguePinsShown(StoryFlowComponent c)
        {
            var state = c.GetCurrentDialogue();
            return state.Character?.Name + " | " + state.Text + " | " + state.Image?.name;
        }

        private static void DialoguePinsWired(string speaker)
        {
            WithLoopStory(false, DialoguePinStory(true, speaker), (c, errors) =>
            {
                DialoguePinsEnterL(c);
                AssertEqual("Bob | Bob speaks | wired", DialoguePinsShown(c), "the line shows the wired character and image");
                AssertEqual("Bob", c.GetContext().FindCharacter(c.GetCurrentDialogue().CharacterReference)?.Name, "the line's character reference is the wired one");
                AssertEqual(0, errors.Count, "no error");
            });
        }

        private static void DialoguePinsPicked()
        {
            WithLoopStory(false, DialoguePinStory(false), (c, errors) =>
            {
                DialoguePinsEnterL(c);
                AssertEqual("Alice | Alice speaks | picked", DialoguePinsShown(c), "the line shows the picked character and image");
                AssertEqual(0, errors.Count, "no error");
            });
        }

        private static void DialoguePinsKeptOnRerender()
        {
            WithLoopStory(false, DialoguePinStory(true), (c, errors) =>
            {
                DialoguePinsEnterL(c);
                var context = c.GetContext();
                context.GlobalVariables["speaker"].Value.SetString("characters/carol.sfc");
                context.LocalVariables["pic"].Value.SetString("img/picked.png");
                context.LocalVariables["voice"].Value.SetString("aud/picked.wav");
                c.SelectOption("stay");
                AssertEqual("L", c.GetCurrentDialogue()?.NodeId, "Stay shows L again");
                AssertEqual("Bob | Bob speaks | wired", DialoguePinsShown(c), "the line keeps what its pins gave on entry");
                c.SelectOption("next");
                AssertEqual("B", c.GetCurrentDialogue()?.NodeId, "Next reaches B");
                AssertEqual("Bob", context.FindCharacter(context.LocalVariables["shownChar"].Value.GetString())?.Name, "the Character output gives the speaker shown");
                AssertEqual("img/wired.png", context.LocalVariables["shownImg"].Value.GetString(), "the Image output gives the image shown");
                AssertEqual("aud/wired.wav", context.LocalVariables["shownAud"].Value.GetString(), "the Audio output gives the audio taken");
                AssertEqual(0, errors.Count, "no error");
            });
        }

        private static void DialoguePinsOutputs()
        {
            foreach (bool wired in new[] { true, false })
                WithLoopStory(false, DialoguePinStory(wired), (c, errors) =>
                {
                    DialoguePinsEnterL(c);
                    c.SelectOption("next");
                    AssertEqual("B", c.GetCurrentDialogue()?.NodeId, "Next reaches B");
                    var context = c.GetContext(); var locals = context.LocalVariables;
                    AssertEqual(wired ? "Bob" : "Alice", context.FindCharacter(locals["shownChar"].Value.GetString())?.Name, "Character output, wired " + wired);
                    AssertEqual(wired ? "img/wired.png" : "img/picked.png", locals["shownImg"].Value.GetString(), "Image output, wired " + wired);
                    AssertEqual(wired ? "aud/wired.wav" : "aud/picked.wav", locals["shownAud"].Value.GetString(), "Audio output, wired " + wired);
                    AssertEqual(0, errors.Count, "no error");
                });
        }

        // Start -> Play Audio(aud/a.wav) -> Set Audio(Out = Play Audio's audio output) -> line Done.
        private static void DialoguePlayAudioOutput()
        {
            var main = LoopScript(@"[{'id':'play','type':'playAudio','value':'aud/a.wav'},{'id':'set','type':'setAudio','variable':'out'},
                {'id':'Done','type':'dialogue','choices':[]}]",
                new[] { RegressionEdge("0", "play"), RegressionEdge("play", "set", "output"), RegressionEdge("set", "Done", "1"),
                    RegressionEdge("play", "set", "audio-audio-output", "audio-") },
                "[{'id':'out','name':'Out','type':'audio','value':''}]");
            WithLoopStory(false, new Dictionary<string, JObject> { ["main.json"] = main }, (c, errors) =>
            {
                AssertEqual("Done", c.GetCurrentDialogue()?.NodeId, "the walk reaches the line");
                AssertEqual("aud/a.wav", c.GetContext().LocalVariables["out"].Value.GetString(), "Set Audio reads Play Audio's output");
            });
        }

        // main: Start -> Run Script(sub, Pairs wired from Get Map(Loot)). sub: line Visit, its input Pairs declared empty.
        private static void DialogueRunScriptMapParameter()
        {
            var call = new JObject { ["id"] = "call", ["type"] = "runScript", ["script"] = "sub.json", ["scriptInterface"] = JObject.Parse(
                "{'parameters':[{'id':'p_map','name':'pairs','type':'map','keyType':'string','valueType':'integer'}],'outputs':[]}") };
            var scripts = new Dictionary<string, JObject> {
                ["main.json"] = LoopScript("[{'id':'loot','type':'getMap','variable':'loot','keyType':'string','valueType':'integer'}," + call + "]",
                    new[] { RegressionEdge("0", "call"), RegressionEdge("loot", "call", "map-string-integer", "map-string-integer-param-p_map") },
                    "[{'id':'loot','name':'Loot','type':'map','keyType':'string','valueType':'integer','value':[{'key':'gold','value':3},{'key':'gem','value':1}]}]"),
                ["sub.json"] = LoopScript("[{'id':'Visit','type':'dialogue','choices':[]}]", new[] { RegressionEdge("0", "Visit") },
                    "[{'id':'v_map','name':'pairs','type':'map','keyType':'string','valueType':'integer','value':[],'isInput':true}]") };
            WithLoopStory(false, scripts, (c, errors) =>
            {
                AssertEqual("sub.json:Visit", LoopAt(c), "the script was called");
                AssertEqual(2, c.GetContext().LocalVariables["v_map"].Value.GetMap().Count, "the wired map reaches the parameter");
                AssertEqual(0, errors.Count, "no error");
            });
        }
    }
}
