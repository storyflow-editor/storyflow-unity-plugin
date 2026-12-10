using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Layout = StoryFlow.UI.Templates.StoryFlowWheelLayout;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The dialogue wheel's geometry against the golden StoryFlow Editor writes from its runtime-layout.js
    /// (TemplateFixtures/wheel-golden.json, the editor's tests/ui-parity/wheel-golden.json copied as it is). Every
    /// value of StoryFlowWheelLayout is written in the golden's shape and compared with the golden's: numbers within
    /// <see cref="Tolerance"/>, strings and nulls exactly and colours per channel within half a step of 255. A shade's
    /// stop offsets are compared as the percents the runtime writes. The golden gives the arrow's slide as a percent of
    /// its box, which is compared in du through that box. A section or key the golden gains fails here until this test
    /// compares it.
    /// </summary>
    public class WheelLayoutTests
    {
        // The runtime rounds to a thousandth and the layout returns floats.
        private const double Tolerance = 0.0011;
        private const double ColorTolerance = 0.5 / 255;

        private static readonly Lazy<JObject> Golden = new Lazy<JObject>(() => JObject.Parse(
            File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "TemplateFixtures", "wheel-golden.json"))));

        [Test]
        public void TheGoldenHoldsOnlyWhatThisTestCompares()
        {
            Assert.That(Golden.Value.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
                { "source", "WHEEL", "WHEEL_POINTER", "slots", "angles", "turns", "leaderColors", "hubFills", "dark", "cases" }));
            Assert.That((string)Golden.Value["source"], Is.EqualTo("src/renderer/runtime/runtime-layout.js"));
            Assert.That(Golden.Value["cases"], Is.Not.Empty);
        }

        [Test]
        public void TheConstantsAreTheGoldens()
        {
            var check = new GoldenCheck();
            check.Compare("WHEEL", Constants(typeof(Layout.WHEEL)), Golden.Value["WHEEL"]);
            check.Compare("WHEEL_POINTER", Constants(typeof(Layout.WHEEL_POINTER)), Golden.Value["WHEEL_POINTER"]);
            check.Pass();
        }

        [Test]
        public void SlotsAreTheGoldens()
        {
            var check = new GoldenCheck();
            foreach (var count in ((JObject)Golden.Value["slots"]).Properties())
            {
                var slots = Layout.Slots(int.Parse(count.Name, CultureInfo.InvariantCulture));
                check.Compare($"Slots({count.Name})", slots == null ? (JToken)JValue.CreateNull() : new JArray(slots), count.Value);
            }
            check.Pass();
        }

        [Test]
        public void SlotAnglesAreTheGoldens()
        {
            var check = new GoldenCheck();
            foreach (var slot in ((JObject)Golden.Value["angles"]).Properties())
                check.Compare($"SlotAngle({slot.Name})", new JValue(Layout.SlotAngle(slot.Name)), slot.Value);
            check.Pass();
        }

        [Test]
        public void PointerTurnsAreTheGoldens()
        {
            var check = new GoldenCheck();
            foreach (JArray turn in Golden.Value["turns"])
                check.Compare($"PointerTurn({turn[0]}, {turn[1]})", new JValue(Layout.PointerTurn((float)turn[0], (float)turn[1])), turn[2]);
            check.Pass();
        }

        [Test]
        public void LeaderColorsAreTheGoldens()
        {
            // The runtime keeps a fill that isn't a hex colour (the golden's transparent) as it is given. A fill here
            // is always a Color, so such a fill has no input here and is skipped.
            var check = new GoldenCheck();
            var hexFills = 0;
            foreach (JArray pair in Golden.Value["leaderColors"])
            {
                if (!IsHex((string)pair[0])) continue;
                hexFills++;
                check.SameColor($"LeaderColor({pair[0]})", Layout.LeaderColor(Hex((string)pair[0])), Hex((string)pair[1]));
            }
            Assert.That(hexFills, Is.GreaterThan(0), "The golden has no hex fill to compare");
            check.Pass();
        }

        [Test]
        public void HubFillsAreTheGoldens()
        {
            // The runtime fills the hub with HUB.COLOR at both ends for a fill that isn't a hex colour (the golden's
            // red). A fill here is always a Color, so such a fill has no input here and is skipped.
            var check = new GoldenCheck();
            var hexFills = 0;
            foreach (JArray pair in Golden.Value["hubFills"])
            {
                if (!IsHex((string)pair[0])) continue;
                hexFills++;
                var label = $"HubFill({pair[0]})";
                var expected = (JObject)pair[1];
                check.Keys(label, expected, "far", "near");
                var (far, near) = Layout.HubFill(Hex((string)pair[0]));
                check.SameColor(label + ".far", far, Rgba(expected["far"]));
                check.SameColor(label + ".near", near, Rgba(expected["near"]));
            }
            Assert.That(hexFills, Is.GreaterThan(0), "The golden has no hex fill to compare");
            check.Pass();
        }

        [Test]
        public void DarkColoursAreTheGoldens()
        {
            var check = new GoldenCheck();
            var dark = (JObject)Golden.Value["dark"];
            check.Keys("dark", dark, "back", "backEdge", "leaderEdge");
            check.SameColor("BackColor", Layout.BackColor, Rgba(dark["back"]));
            check.SameColor("EdgeColor (the back's line)", Layout.EdgeColor, Rgba(dark["backEdge"]));
            check.SameColor("EdgeColor (a leader's edge)", Layout.EdgeColor, Rgba(dark["leaderEdge"]));
            check.Pass();
        }

        // A wheel in a game's own prefab keeps its field defaults: they must be the golden's dark, so it gets the look
        // with no resave.
        [Test]
        public void TheWheelsDarkFieldsDefaultToTheGoldens()
        {
            var host = new GameObject("Wheel", typeof(RectTransform));
            try
            {
                var wheel = host.AddComponent<StoryFlow.UI.Templates.StoryFlowWheelGraphic>();
                var dark = (JObject)Golden.Value["dark"];
                var check = new GoldenCheck();
                check.SameColor("backFill", wheel.backFill, Rgba(dark["back"]));
                check.SameColor("edgeColor (the back's line)", wheel.edgeColor, Rgba(dark["backEdge"]));
                check.SameColor("edgeColor (a leader's edge)", wheel.edgeColor, Rgba(dark["leaderEdge"]));
                check.Pass();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void EveryCaseIsTheGoldens()
        {
            var check = new GoldenCheck();
            foreach (JObject wheelCase in Golden.Value["cases"])
            {
                var size = (JArray)wheelCase["size"];
                var gap = (float)wheelCase["gap"];
                var expected = (JObject)wheelCase.DeepClone();
                expected.Remove("size");
                expected.Remove("gap");
                // The runtime writes the arrow's slide as a percent of its box (translateX). PointerOut gives du.
                var pointer = (JObject)expected["pointer"];
                pointer["out"] = (double)pointer["outPercent"] / 100 * (double)pointer["box"][2];
                pointer.Remove("outPercent");
                check.Compare($"{size[0]}x{size[1]} gap {gap}", CaseJson(Layout.Compute((float)size[0], (float)size[1], gap)), expected);
            }
            check.Pass();
        }

        // The shapes that take the pointer, as runtime-layout.js builds them: a slot's share of the hub is the hub's centre
        // and then the inner arc its segment ends on, first angle to last, so the two make one wedge; its leader's band
        // runs from the leader's start to its label's edge, LEADER.HIT wide about the line.
        [Test]
        public void EachSlotsShareOfTheHubMeetsItsSegmentAndItsBandReachesItsLabel()
        {
            var g = Layout.Compute(1100f, 320f, 16f);
            const int n = Layout.WHEEL.ARC_POINTS;
            foreach (var slot in Layout.Slots(6))
            {
                var part = g.Slots[slot];
                var hub = Layout.Placed(part.HubHit);
                Assert.That(hub, Has.Length.EqualTo(n + 1), slot);
                Assert.That(hub[0].x, Is.EqualTo(g.Cx).Within(0.002f), slot + ": from the hub's centre");
                Assert.That(hub[0].y, Is.EqualTo(g.Hy).Within(0.002f), slot);
                var inner = Layout.Placed(part).Skip(n).Reverse().ToArray();
                for (int i = 0; i < n; i++)
                {
                    Assert.That(hub[i + 1].x, Is.EqualTo(inner[i].x).Within(0.002f), slot + ": along the segment's inner arc");
                    Assert.That(hub[i + 1].y, Is.EqualTo(inner[i].y).Within(0.002f), slot);
                }
                var band = Layout.Placed(part.LeaderHit);
                var line = Layout.Placed(part.Leader);
                bool right = slot.StartsWith("right-", StringComparison.Ordinal);
                float labelEdge = right ? part.Label.X : part.Label.X + part.Label.Width;
                Assert.That(band[2].x, Is.EqualTo(labelEdge).Within(0.002f), slot + ": the band ends at its label");
                Assert.That(band[3].x, Is.EqualTo(labelEdge).Within(0.002f), slot);
                Assert.That(Mathf.Abs(band[3].y - band[2].y), Is.EqualTo((float)Layout.WHEEL.LEADER.HIT).Within(0.002f), slot + ": LEADER.HIT wide");
                Assert.That(Vector2.Distance((band[0] + band[5]) / 2f, (line[0] + line[5]) / 2f), Is.LessThan(0.002f), slot + ": from the leader's start");
            }
        }

        [Test]
        public void HubRectRoundsANegativeHalfUpAsMathRoundDoes()
        {
            // The golden can't tell JavaScript's Math.round from Math.Round: they differ only on a half, by a
            // thousandth, within Tolerance. A hub whose left edge falls at -0.0625 starts at -0.062 as the runtime
            // writes it, where rounding away from zero gives -0.063. Its height of 0.0625 is 0.063, where rounding
            // to even gives 0.062.
            var g = new Layout.WheelGeometry(0, 0, 0, 0, 0.0625f,
                new Dictionary<string, Layout.WheelPart>(), new Dictionary<string, Layout.WheelShape>());
            var hub = Layout.HubRect(g);
            Assert.That(new[] { hub.x, hub.y, hub.width, hub.height },
                Is.EqualTo(new[] { -0.062f, -0.031f, 0.125f, 0.063f }).Within(1e-6f));
        }

        /// <summary>A constants class in the golden's shape: its public constants by name, its nested classes as objects.</summary>
        private static JObject Constants(Type type)
        {
            var constants = new JObject();
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var value = field.GetValue(null);
                constants[field.Name] = value is IEnumerable<(double X, double Y)> points
                    ? new JArray(points.Select(p => new JArray(p.X, p.Y)))
                    : new JValue(value);
            }
            foreach (var nested in type.GetNestedTypes(BindingFlags.Public))
                constants[nested.Name] = Constants(nested);
            return constants;
        }

        /// <summary>Everything the layout gives for one wheel, in the shape of one of the golden's cases.</summary>
        private static JObject CaseJson(Layout.WheelGeometry g)
        {
            var shade = new JObject();
            foreach (var slot in g.Slots)
                shade[slot.Key] = ShadeJson(Layout.Shade(g, slot.Value.Box));
            foreach (var stretch in g.Stretches)
                shade["stretch-" + stretch.Key] = ShadeJson(Layout.Shade(g, stretch.Value.Box));
            return new JObject
            {
                ["geometry"] = new JObject
                {
                    ["cx"] = g.Cx,
                    ["cy"] = g.Cy,
                    ["hy"] = g.Hy,
                    ["outer"] = g.Outer,
                    ["inner"] = g.Inner,
                    ["slots"] = new JObject(g.Slots.Select(s => new JProperty(s.Key, PartJson(s.Value)))),
                    ["stretches"] = new JObject(g.Stretches.Select(s => new JProperty(s.Key, ShapeJson(s.Value)))),
                },
                ["back"] = new JObject { ["box"] = RectJson(Layout.BackRect(g)), ["edge"] = Layout.WHEEL.EDGE.WIDTH },
                ["hub"] = RectJson(Layout.HubRect(g)),
                ["rims"] = new JObject
                {
                    ["outer"] = RectJson(Layout.RimRect(g, "outer")),
                    ["inner"] = RectJson(Layout.RimRect(g, "inner")),
                },
                ["pointer"] = new JObject
                {
                    ["box"] = RectJson(Layout.PointerBox(g)),
                    ["points"] = PointsJson(Layout.PointerPoints(g)),
                    ["out"] = Layout.PointerOut(g),
                    ["circle"] = RectJson(Layout.PointerCircleRect(g)),
                },
                ["shade"] = shade,
            };
        }

        private static JObject PartJson(Layout.WheelPart part)
        {
            var json = ShapeJson(part);
            json["label"] = new JObject
            {
                ["x"] = part.Label.X,
                ["y"] = part.Label.Y,
                ["width"] = part.Label.Width,
                ["align"] = part.Label.Align,
            };
            json["leader"] = ShapeJson(part.Leader);
            json["edge"] = ShapeJson(part.Edge);
            json["hubHit"] = ShapeJson(part.HubHit);
            json["leaderHit"] = ShapeJson(part.LeaderHit);
            return json;
        }

        private static JObject ShapeJson(Layout.WheelShape shape) =>
            new JObject { ["box"] = RectJson(shape.Box), ["points"] = PointsJson(shape.Points) };

        private static JObject ShadeJson(Layout.WheelShade shade) =>
            new JObject { ["dark"] = GradientJson(shade.Dark), ["light"] = GradientJson(shade.Light) };

        // A stop's offset runs from 0 to 1 here and is a percent in the golden.
        private static JObject GradientJson(Layout.WheelGradient gradient) => new JObject
        {
            ["radii"] = VectorJson(gradient.Radii),
            ["at"] = VectorJson(gradient.At),
            ["stops"] = new JArray(gradient.Stops.Select(stop => new JArray(stop.Offset * 100.0, stop.Alpha))),
        };

        private static JArray RectJson(Rect rect) => new JArray(rect.x, rect.y, rect.width, rect.height);

        private static JArray VectorJson(Vector2 vector) => new JArray(vector.x, vector.y);

        private static JArray PointsJson(Vector2[] points) => new JArray(points.Select(VectorJson));

        /// <summary>A fill the runtime reads as a colour: # and 6 or 8 hex digits.</summary>
        private static bool IsHex(string fill) => Regex.IsMatch(fill, "^#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$");

        private static Color Hex(string hex) => new Color32(HexByte(hex, 1), HexByte(hex, 3), HexByte(hex, 5),
            hex.Length == 9 ? HexByte(hex, 7) : (byte)255);

        private static byte HexByte(string hex, int at) =>
            byte.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        /// <summary>The golden's [r, g, b, alpha]: the channels from 0 to 255, the alpha from 0 to 1.</summary>
        private static Color Rgba(JToken rgba) => new Color(
            (float)((double)rgba[0] / 255), (float)((double)rgba[1] / 255), (float)((double)rgba[2] / 255), (float)rgba[3]);

        /// <summary>What one test compared and every difference it found, reported together when the test ends.</summary>
        private sealed class GoldenCheck
        {
            private readonly List<string> failures = new List<string>();
            private int compared;

            /// <summary>
            /// Compares a value of the layout, written in the golden's shape, with the golden's: objects by their
            /// keys, arrays item by item, numbers within <see cref="Tolerance"/> and the rest, strings and nulls,
            /// exactly.
            /// </summary>
            public void Compare(string label, JToken actual, JToken expected)
            {
                switch (expected.Type)
                {
                    case JTokenType.Object:
                        var keys = ((JObject)expected).Properties().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal).ToList();
                        var actualKeys = actual is JObject json
                            ? json.Properties().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal).ToList()
                            : null;
                        if (actualKeys == null || !actualKeys.SequenceEqual(keys))
                        {
                            Differs(label + ": keys", actualKeys == null ? Show(actual) : string.Join(", ", actualKeys), string.Join(", ", keys));
                            return;
                        }
                        foreach (var key in keys) Compare(label + "." + key, actual[key], expected[key]);
                        return;
                    case JTokenType.Array:
                        var items = (JArray)expected;
                        if (!(actual is JArray actualItems) || actualItems.Count != items.Count)
                        {
                            Differs(label + ": items", Show(actual), Show(expected));
                            return;
                        }
                        for (var i = 0; i < items.Count; i++) Compare($"{label}[{i}]", actualItems[i], items[i]);
                        return;
                    case JTokenType.Integer:
                    case JTokenType.Float:
                        if (actual is JValue number && (number.Type == JTokenType.Integer || number.Type == JTokenType.Float))
                            Number(label, (double)number, (double)expected, Tolerance);
                        else
                            Differs(label, Show(actual), Show(expected));
                        return;
                    default:
                        compared++;
                        if (!JToken.DeepEquals(actual, expected)) Differs(label, Show(actual), Show(expected));
                        return;
                }
            }

            /// <summary>Holds the golden's object to these keys, so a key it gains fails until the test compares it.</summary>
            public void Keys(string label, JObject expected, params string[] keys)
            {
                compared++;
                var held = expected.Properties().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal);
                var compares = keys.OrderBy(k => k, StringComparer.Ordinal);
                if (!compares.SequenceEqual(held)) Differs(label + ": keys", string.Join(", ", compares), string.Join(", ", held));
            }

            /// <summary>Compares two colours channel by channel within <see cref="ColorTolerance"/>.</summary>
            public void SameColor(string label, Color actual, Color expected)
            {
                for (var channel = 0; channel < 4; channel++)
                    Number($"{label}.{"rgba"[channel]}", actual[channel], expected[channel], ColorTolerance);
            }

            /// <summary>Fails the test with every difference found. A test that compared nothing fails too.</summary>
            public void Pass()
            {
                TestContext.WriteLine($"{compared} values compared");
                Assert.That(failures, Is.Empty,
                    $"{failures.Count} of {compared} values differ from the golden:\n" + string.Join("\n", failures.Take(40)));
                Assert.That(compared, Is.GreaterThan(0), "Nothing was compared");
            }

            private void Number(string label, double actual, double expected, double tolerance)
            {
                compared++;
                if (!(Math.Abs(actual - expected) <= tolerance))
                    Differs(label, actual.ToString("R", CultureInfo.InvariantCulture), expected.ToString("R", CultureInfo.InvariantCulture));
            }

            private void Differs(string label, string actual, string expected) =>
                failures.Add($"{label}: got {actual}, expected {expected}");

            private static string Show(JToken token) => token == null ? "nothing" : token.ToString(Formatting.None);
        }
    }
}
