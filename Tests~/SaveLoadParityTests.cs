using System.Collections.Generic;
using StoryFlow.Data;
using UnityEngine;

namespace StoryFlow.Tests
{
    /// <summary>
    /// What a load lands on: the project's values first, then each saved value its declaration
    /// still takes. The rule the HTML runtime and the Unreal and Godot plugins load by, so a save
    /// made before the project changed still loads into it.
    ///
    /// Every project value here differs from the saved one and from the session write before the
    /// load, so a load that kept the session's state, or skipped a value, cannot pass.
    /// </summary>
    internal static partial class Program
    {
        private static void RunSaveLoadParityTests()
        {
            Run(nameof(LoadPutsSavedGlobalsOntoTheProject), LoadPutsSavedGlobalsOntoTheProject);
            Run(nameof(LoadKeepsCharactersAddedSinceTheSave), LoadKeepsCharactersAddedSinceTheSave);
            Run(nameof(LoadSkipsCharacterValuesThatNoLongerFit), LoadSkipsCharacterValuesThatNoLongerFit);
            Run(nameof(LoadKeepsAuthoredNamesAndRestoresWrittenOnes), LoadKeepsAuthoredNamesAndRestoresWrittenOnes);
        }

        /// <summary>
        /// A save from before the project changed: Mood was text then, Rank had a "captain" option,
        /// Trust did not exist yet and Gone has been deleted since.
        /// </summary>
        private static void LoadPutsSavedGlobalsOntoTheProject()
        {
            SetManagerProject(ParityProject());
            try
            {
                var manager = StoryFlowManager.Instance;
                manager.GlobalVariables["var_trust"].Value = StoryFlowVariant.Bool(false);
                AssertTrue(manager.ImportState(@"{""version"":""1"",""globalVariables"":{
                    ""var_gold"":{""id"":""var_gold"",""name"":""Gold"",""type"":""Integer"",""isArray"":false,""value"":40},
                    ""var_mood"":{""id"":""var_mood"",""name"":""Mood"",""type"":""String"",""isArray"":false,""value"":""happy""},
                    ""var_rank"":{""id"":""var_rank"",""name"":""Rank"",""type"":""Enum"",""isArray"":false,""value"":""captain""},
                    ""var_items"":{""id"":""var_items"",""name"":""Items"",""type"":""String"",""isArray"":true,""value"":[""map"",""rope""]},
                    ""var_gone"":{""id"":""var_gone"",""name"":""Gone"",""type"":""Integer"",""isArray"":false,""value"":5}
                    },""characters"":{},""usedOnceOnlyOptions"":[],""dataAssets"":{}}"), "the older save loads");

                var globals = manager.GlobalVariables;
                AssertEqual(5, globals.Count, "the loaded game has the project's five variables");
                AssertTrue(!globals.ContainsKey("var_gone"), "a saved variable the project deleted is dropped");
                AssertEqual(40, globals["var_gold"].Value.GetInt(), "a saved value that still fits comes back");
                AssertEqual("calm", globals["var_mood"].Value.GetEnum(), "a value saved as another type leaves the project's value");
                AssertEqual("private", globals["var_rank"].Value.GetEnum(), "an enum option the project no longer has leaves the project's value");
                AssertTrue(globals["var_rank"].EnumValues.Contains("sergeant"), "and the options stay the project's");
                var items = globals["var_items"].Value.ArrayValue;
                AssertEqual(2, items?.Count ?? -1, "a saved list comes back whole");
                AssertEqual("rope", items != null && items.Count > 1 ? items[1].GetString() : null, "in its saved order");
                AssertTrue(globals["var_trust"].Value.GetBool(), "a variable added since the save has the project's value, not the session's");
            }
            finally { ClearManager(); }
        }

        /// <summary>
        /// THE reported bug in the Unreal plugin, pinned here for parity: a character made after the
        /// save must still be there after loading it, with the project's values, not the session's.
        /// </summary>
        private static void LoadKeepsCharactersAddedSinceTheSave()
        {
            SetManagerProject(ParityProject());
            try
            {
                var manager = StoryFlowManager.Instance;
                manager.RuntimeCharacters["newcomer"].Variables["Title"] = StoryFlowVariant.String("session title");
                ParityField(manager.RuntimeCharacters["newcomer"], "Title").Value = manager.RuntimeCharacters["newcomer"].Variables["Title"];
                ParityField(manager.RuntimeCharacters["villain"], "Coins").Value = StoryFlowVariant.Int(42);
                manager.RuntimeCharacters["villain"].Variables["Coins"] = StoryFlowVariant.Int(42);

                AssertTrue(manager.ImportState(@"{""version"":""1"",""globalVariables"":{},""characters"":{
                    ""hero"":{""name"":""Hero"",""nameKey"":""Hero"",""image"":""portraits/hero.png"",""variables"":{
                        ""Coins"":{""id"":""var_coins"",""name"":""Coins"",""type"":""Integer"",""isArray"":false,""value"":55}}}
                    },""usedOnceOnlyOptions"":[],""dataAssets"":{}}"), "the save loads");

                var characters = manager.RuntimeCharacters;
                AssertEqual(3, characters.Count, "all three of the project's characters are loaded");
                AssertTrue(characters.ContainsKey("newcomer"), "the newcomer is among them");
                AssertEqual("Newcomer", characters["newcomer"].Name, "with its name");
                AssertEqual("the new", characters["newcomer"].Variables["Title"].GetString(), "and the project's value, not the session's");
                AssertEqual("the new", ParityField(characters["newcomer"], "Title").Value.GetString(), "in both of the character's tables");
                AssertEqual(1, characters["villain"].Variables["Coins"].GetInt(), "a character the save left out has the project's values");
                AssertEqual(55, characters["hero"].Variables["Coins"].GetInt(), "the saved value reached the hero");
            }
            finally { ClearManager(); }
        }

        private static void LoadSkipsCharacterValuesThatNoLongerFit()
        {
            SetManagerProject(ParityProject());
            try
            {
                var manager = StoryFlowManager.Instance;
                AssertTrue(manager.ImportState(@"{""version"":""1"",""globalVariables"":{},""characters"":{
                    ""hero"":{""name"":""Hero"",""nameKey"":""Hero"",""image"":""portraits/hero.png"",""variables"":{
                        ""Title"":{""id"":""var_title"",""name"":""Title"",""type"":""String"",""isArray"":false,""value"":""saved title""},
                        ""Coins"":{""id"":""var_coins"",""name"":""Coins"",""type"":""String"",""isArray"":false,""value"":""lots""},
                        ""Inventory"":{""id"":""var_inventory"",""name"":""Inventory"",""type"":""String"",""isArray"":false,""value"":""sword""},
                        ""Reputation"":{""id"":""var_reputation"",""name"":""Reputation"",""type"":""Map"",""isArray"":false,""keyType"":""String"",""valueType"":""String"",""value"":[{""key"":""guards"",""value"":""friendly""}]},
                        ""Nickname"":{""id"":""var_nickname"",""name"":""Nickname"",""type"":""String"",""isArray"":false,""value"":""sneaky""}}},
                    ""ghost"":{""name"":""Ghost"",""image"":"""",""variables"":{}}
                    },""usedOnceOnlyOptions"":[],""dataAssets"":{}}"), "the save loads");

                var characters = manager.RuntimeCharacters;
                var hero = characters["hero"];
                AssertTrue(!characters.ContainsKey("ghost"), "a saved character the project no longer has is not loaded");
                AssertEqual("saved title", hero.Variables["Title"].GetString(), "a value that still fits comes back");
                AssertEqual(7, hero.Variables["Coins"].GetInt(), "a value saved as another type leaves the project's value");
                AssertEqual(2, hero.Variables["Inventory"].ArrayValue?.Count ?? -1, "a single value saved for a list leaves the project's list");
                AssertEqual(2, hero.Variables["Reputation"].MapValue?.Count ?? -1, "a map saved with another value type leaves the project's map");
                AssertTrue(!hero.Variables.ContainsKey("Nickname"), "a saved variable the hero no longer declares is not added");
            }
            finally { ClearManager(); }
        }

        private static void LoadKeepsAuthoredNamesAndRestoresWrittenOnes()
        {
            SetManagerProject(ParityProject());
            try
            {
                var manager = StoryFlowManager.Instance;
                AssertTrue(manager.ImportState(@"{""version"":""1"",""globalVariables"":{},""characters"":{
                    ""hero"":{""name"":""Sir Hero"",""image"":""portraits/hero.png"",""variables"":{}},
                    ""villain"":{""name"":""Old Villain"",""nameKey"":""villain.old_name"",""image"":"""",""variables"":{}}
                    },""usedOnceOnlyOptions"":[],""dataAssets"":{}}"), "the save loads");

                var characters = manager.RuntimeCharacters;
                AssertEqual("Sir Hero", characters["hero"].Name, "a name the story wrote comes back");
                AssertTrue(characters["hero"].NameKey == null, "still as written text");
                AssertEqual("Villain", characters["villain"].Name, "an authored name keeps the project's name");
                AssertEqual("Villain", characters["villain"].NameKey, "and stays authored");
            }
            finally { ClearManager(); }
        }

        private static StoryFlowProjectAsset ParityProject()
        {
            var p = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            p.GlobalVariableEntries.Add(new() { Id = "var_gold", Name = "Gold", Type = StoryFlowVariableType.Integer, DefaultValueJson = "10" });
            p.GlobalVariableEntries.Add(new() { Id = "var_mood", Name = "Mood", Type = StoryFlowVariableType.Enum, DefaultValueJson = "calm", EnumValues = new() { "calm", "angry" } });
            p.GlobalVariableEntries.Add(new() { Id = "var_rank", Name = "Rank", Type = StoryFlowVariableType.Enum, DefaultValueJson = "private", EnumValues = new() { "private", "sergeant" } });
            p.GlobalVariableEntries.Add(new() { Id = "var_items", Name = "Items", Type = StoryFlowVariableType.String, IsArray = true, DefaultValueJson = "[\"map\"]" });
            p.GlobalVariableEntries.Add(new() { Id = "var_trust", Name = "Trust", Type = StoryFlowVariableType.Boolean, DefaultValueJson = "true" });

            p.CharacterReferences.Add(new() { Path = "hero", Asset = ParityCharacter("Hero", "portraits/hero.png",
                ParityScalar("var_title", "Title", StoryFlowVariant.String("the bold")),
                ParityScalar("var_coins", "Coins", StoryFlowVariant.Int(7)),
                ParityList("var_inventory", "Inventory", "sword", "shield"),
                ParityMap("var_reputation", "Reputation", ("guards", 3), ("thieves", 5))) });
            p.CharacterReferences.Add(new() { Path = "villain", Asset = ParityCharacter("Villain", "",
                ParityScalar("var_coins", "Coins", StoryFlowVariant.Int(1))) });
            p.CharacterReferences.Add(new() { Path = "newcomer", Asset = ParityCharacter("Newcomer", "",
                ParityScalar("var_title", "Title", StoryFlowVariant.String("the new"))) });
            return p;
        }

        private static StoryFlowCharacterAsset ParityCharacter(string name, string image, params StoryFlowVariable[] variables)
        {
            var character = ScriptableObject.CreateInstance<StoryFlowCharacterAsset>();
            character.CharacterName = name;
            character.ImageAssetKey = image;
            character.Variables.AddRange(variables);
            return character;
        }

        private static StoryFlowVariable ParityScalar(string id, string name, StoryFlowVariant value) =>
            new StoryFlowVariable { Id = id, Name = name, Type = value.Type, Value = value };

        private static StoryFlowVariable ParityList(string id, string name, params string[] items)
        {
            var elements = new List<StoryFlowVariant>();
            foreach (var item in items) elements.Add(StoryFlowVariant.String(item));
            return new StoryFlowVariable
            {
                Id = id, Name = name, Type = StoryFlowVariableType.String, IsArray = true,
                Value = new StoryFlowVariant { Type = StoryFlowVariableType.String, ArrayValue = elements }
            };
        }

        private static StoryFlowVariable ParityMap(string id, string name, params (string Key, int Value)[] entries)
        {
            var list = new List<StoryFlowMapEntry>();
            foreach (var (key, value) in entries) list.Add(new StoryFlowMapEntry { Key = StoryFlowVariant.String(key), Value = StoryFlowVariant.Int(value) });
            var variant = new StoryFlowVariant();
            variant.SetMap(list);
            return new StoryFlowVariable
            {
                Id = id, Name = name, Type = StoryFlowVariableType.Map,
                KeyType = StoryFlowVariableType.String, ValueType = StoryFlowVariableType.Integer, Value = variant
            };
        }

        private static StoryFlowVariable ParityField(StoryFlowCharacterData character, string name)
        {
            foreach (var field in character.VariablesList)
            {
                if (field.Name == name) return field;
            }
            return null;
        }
    }
}
