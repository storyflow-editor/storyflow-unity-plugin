using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Dialogue Wheel's geometry: a port of the wheel helpers of StoryFlow Editor's runtime-layout.js, the one home
    /// of the wheel's proportions, so the templates draw the ring the editor draws. The template tests hold it to the
    /// golden the editor writes from that file.
    /// </summary>
    /// <remarks>
    /// The wheel is a thin ring of six segments around a hub, lying tilted back, each option's label outside its
    /// segment at the end of a leader line. Lengths are in the units of the size <see cref="Compute"/> is given, from
    /// the widget's top left with y down. Angles are in degrees, 0 pointing right and y down. It works in double, rounds
    /// to a thousandth where the runtime rounds, the way JavaScript's Math.round rounds, and gives floats.
    /// </remarks>
    public static class StoryFlowWheelLayout
    {
        /// <summary>
        /// The wheel's proportions, as runtime-layout.js gives them. The ring's size follows the widget's height, or its
        /// width where that is narrower: the outer radius is the smaller of OUTER of the height and OUTER_W of the
        /// width. INNER is the inner radius over the outer one. Everything on the ring lies in its plane, squashed to
        /// TILT of its height; the labels stay upright. The hub is raised: its centre sits RISE outer radii above the
        /// ring's, so the ring's far side is thinner than its near side. The inner edge, its rim, the hub, the pointer
        /// and the shadow centre on the hub's centre; the outer edge, its rim, the leaders' starts, the labels' heights
        /// and the light on the ring's. GAP_DEG is the gap between neighbouring sections, ARC_POINTS the points along
        /// each of a section's two arcs and RIM the width of the lines along the ring's two edges. WIDTH by HEIGHT is
        /// the templates' wheel in the 1080 design frame. BACK and EDGE keep the wheel readable over a light scene and
        /// leave it as it is over a dark one.
        /// </summary>
        public static class WHEEL
        {
            public const double OUTER = 0.48;
            public const double OUTER_W = 0.14;
            public const double INNER = 0.82;
            public const double TILT = 0.5;
            public const double RISE = 0.04;
            public const double GAP_DEG = 1.5;
            public const int ARC_POINTS = 8;
            public const double RIM = 1;
            public const double WIDTH = 1100;
            public const double HEIGHT = 320;

            /// <summary>
            /// A leader line is WIDTH wide. It starts GAP outer radii outside its segment's middle (0: on the ring's
            /// edge, meeting the outer rim), slants to its label's height REACH outer radii beyond the ring's side, then
            /// runs level for TAIL outer radii. A band HIT wide along it, on across the gap to its label, takes the
            /// pointer for its option (<see cref="WheelPart.LeaderHit"/>): the line is too thin to aim at.
            /// </summary>
            public static class LEADER
            {
                public const double WIDTH = 2;
                public const double GAP = 0;
                public const double REACH = 0.4;
                public const double TAIL = 0.12;
                public const double HIT = 16;
            }

            /// <summary>
            /// The hub's fill, top to bottom: COLOR at alpha FAR at its far edge to the rows' normal fill at alpha NEAR
            /// at its near edge (<see cref="HubFill"/>).
            /// </summary>
            public static class HUB
            {
                public const string COLOR = "#07090c";
                public const double FAR = 0.78;
                public const double NEAR = 0.26;
            }

            /// <summary>
            /// The shade over every section in every state (<see cref="Shade"/>): a light, white from nothing at
            /// LIGHT_FROM of the outer edge's ellipse to LIGHT at the edge, and over it a shadow, black from DARK at the
            /// hub's edge to nothing at DARK_TO times the hub's ellipse.
            /// </summary>
            public static class SHADE
            {
                public const double LIGHT = 0.22;
                public const double LIGHT_FROM = 0.86;
                public const double DARK = 0.45;
                public const double DARK_TO = 1.16;
            }

            /// <summary>
            /// The back under the whole ring and its hub (<see cref="BackRect"/>): black at ALPHA inside the outer edge's
            /// ellipse.
            /// </summary>
            public static class BACK
            {
                public const double ALPHA = 0.55;
            }

            /// <summary>
            /// The dark edge, a line black at ALPHA and WIDTH wide: round the back, just outside the ring's outer edge,
            /// and along both sides of each leader line and past its end (<see cref="WheelPart.Edge"/>).
            /// </summary>
            public static class EDGE
            {
                public const double WIDTH = 1.5;
                public const double ALPHA = 0.8;
            }
        }

        /// <summary>
        /// The wheel's pointer, as runtime-layout.js gives it: at rest a circle in the hub, dimmed to REST_OPACITY; with
        /// an option highlighted an arrowhead out of the hub, pointing to the middle of that option's segment at full
        /// strength. Both lie in the ring's plane, squashed to TILT about the hub's centre. POINTS is the arrow's
        /// outline pointing right, in outer radii about its own middle with y down: the tip, a back corner, the notch
        /// and the other back corner. Its box is a square on the hub, BOX outer radii from the middle to each side.
        /// Out, the arrow sits OUT outer radii from the hub. It slides there growing from IN_SCALE while the circle, its
        /// radius CIRCLE outer radii, shrinks to IN_SCALE and fades. A turn or a slide takes TURN_MS, and the pointer
        /// goes back to rest REST_DELAY_MS after the highlight goes.
        /// </summary>
        public static class WHEEL_POINTER
        {
            public static readonly IReadOnlyList<(double X, double Y)> POINTS =
                Array.AsReadOnly(new[] { (0.084, 0.0), (-0.084, -0.096), (-0.036, 0.0), (-0.084, 0.096) });
            public const double BOX = 0.1;
            public const double OUT = 0.621;
            public const double IN_SCALE = 0.35;
            public const double CIRCLE = 0.07;
            public const double REST_OPACITY = 0.4;
            public const int TURN_MS = 150;
            public const int REST_DELAY_MS = 450;
        }

        // Each slot's angles, before the gap is taken off both ends.
        private static readonly Dictionary<string, (double From, double To)> Angles = new Dictionary<string, (double From, double To)>
        {
            ["right-top"] = (-75, -25), ["right-middle"] = (-25, 25), ["right-bottom"] = (25, 75),
            ["left-top"] = (205, 255), ["left-middle"] = (155, 205), ["left-bottom"] = (105, 155),
        };

        // The two stretches that close the ring between the sides, in the same terms. They are never options.
        private static readonly Dictionary<string, (double From, double To)> StretchAngles = new Dictionary<string, (double From, double To)>
        {
            ["top"] = (255, 285), ["bottom"] = (75, 105),
        };

        /// <summary>The back's fill: black at BACK.ALPHA.</summary>
        public static readonly Color BackColor = new Color(0f, 0f, 0f, (float)WHEEL.BACK.ALPHA);

        /// <summary>The dark edge's colour, the back's line and each leader's edge: black at EDGE.ALPHA.</summary>
        public static readonly Color EdgeColor = new Color(0f, 0f, 0f, (float)WHEEL.EDGE.ALPHA);

        private static readonly Color HubColor =
            new Color32(HexByte(WHEEL.HUB.COLOR, 1), HexByte(WHEEL.HUB.COLOR, 3), HexByte(WHEEL.HUB.COLOR, 5), 255);

        /// <summary>
        /// The slots <paramref name="count"/> options take, in option order: options 1 to 3 on the right and 4 to 6 on
        /// the left, each side top to bottom. More than six fit no wheel: null, and the template lists them instead.
        /// </summary>
        public static string[] Slots(int count)
        {
            if (count > 6) return null;
            return Side(Math.Min(count, 3)).Select(side => "right-" + side)
                .Concat(Side(count - 3).Select(side => "left-" + side)).ToArray();
        }

        /// <summary>
        /// The wheel in a widget of <paramref name="width"/> by <paramref name="height"/>, its labels
        /// <paramref name="gap"/> after their leader lines: the ring's centre (Cx, Cy), the raised hub's centre's y (Hy)
        /// and the two radii, each slot's segment with its label, its leader line, that line's dark edge and the two
        /// shapes that take the pointer for its option by slot name, and the top and bottom stretches.
        /// </summary>
        public static WheelGeometry Compute(float width, float height, float gap)
        {
            double w = width, h = height;
            var cx = w / 2;
            var cy = h / 2;
            var outer = Math.Min(WHEEL.OUTER * h, WHEEL.OUTER_W * w);
            var inner = WHEEL.INNER * outer;
            var hy = cy - WHEEL.RISE * outer;
            var slots = new Dictionary<string, WheelPart>();
            foreach (var slot in Slots(6))
            {
                var angles = Angles[slot];
                var section = Section(cx, cy, hy, outer, inner, angles);
                var mid = (angles.From + angles.To) / 2 * Math.PI / 180;
                // The label stands upright at its segment's mid-ring height before the tilt.
                var labelY = Px3(cy + (outer + inner) / 2 * Math.Sin(mid));
                var side = slot.StartsWith("right-", StringComparison.Ordinal) ? 1 : -1;
                // The leader starts on the tilted ring's outer edge at the segment's middle (LEADER.GAP outside it),
                // bends at the label's height beyond the ring's side and ends level.
                var start = (X: cx + (1 + WHEEL.LEADER.GAP) * outer * Math.Cos(mid),
                    Y: cy + WHEEL.TILT * (1 + WHEEL.LEADER.GAP) * outer * Math.Sin(mid));
                var bend = (X: cx + side * (1 + WHEEL.LEADER.REACH) * outer, Y: labelY);
                var end = (X: bend.X + side * WHEEL.LEADER.TAIL * outer, Y: labelY);
                var edge = end.X + side * (double)gap;
                var label = side == 1
                    ? new WheelLabel((float)Px3(edge), (float)labelY, (float)Px3(Math.Max(0, w - edge)), "left")
                    : new WheelLabel(0, (float)labelY, (float)Px3(Math.Max(0, edge)), "right");
                var leader = Leader(start, bend, end, side, WHEEL.LEADER.WIDTH / 2);
                // The edge: the same line EDGE.WIDTH wider on each side and EDGE.WIDTH longer at its end.
                var edgeShape = Leader(start, bend, (end.X + side * WHEEL.EDGE.WIDTH, end.Y), side, WHEEL.LEADER.WIDTH / 2 + WHEEL.EDGE.WIDTH);
                // The two shapes that take the pointer: the slot's share of the hub, from the hub's centre out along the
                // inner arc the segment ends on, and a band LEADER.HIT wide along the leader, on to the label's edge.
                var hubOutline = new List<(double X, double Y)> { (Px3(cx), Px3(hy)) };
                Arc(hubOutline, cx, hy, inner, angles.From + WHEEL.GAP_DEG / 2, angles.To - WHEEL.GAP_DEG / 2);
                var hubHit = Shape(hubOutline);
                var leaderHit = Leader(start, bend, (edge, end.Y), side, WHEEL.LEADER.HIT / 2);
                slots[slot] = new WheelPart(section.Box, section.Points, label, leader, edgeShape, hubHit, leaderHit);
            }
            var stretches = new Dictionary<string, WheelShape>
            {
                ["top"] = Section(cx, cy, hy, outer, inner, StretchAngles["top"]),
                ["bottom"] = Section(cx, cy, hy, outer, inner, StretchAngles["bottom"]),
            };
            return new WheelGeometry(
                (float)Px3(cx), (float)Px3(cy), (float)Px3(hy), (float)Px3(outer), (float)Px3(inner), slots, stretches);
        }

        /// <summary>The angle the pointer takes for a <paramref name="slot"/>'s option: the middle of its segment.</summary>
        public static float SlotAngle(string slot)
        {
            var angles = Angles[slot];
            return (float)((angles.From + angles.To) / 2);
        }

        /// <summary>
        /// The angle that reaches <paramref name="to"/> from <paramref name="from"/> the short way round, at most half a
        /// turn away, a half turn going the negative way. It is left unwrapped (350 to 0 gives 360), so a turn from
        /// <paramref name="from"/> to it takes that way.
        /// </summary>
        public static float PointerTurn(float from, float to)
        {
            double a = from, b = to;
            return (float)(a + ((b - a) % 360 + 540) % 360 - 180);
        }

        /// <summary>
        /// A leader line's colour from its segment's <paramref name="fill"/> for the state: the fill at full strength.
        /// The runtime drops an 8-digit hex fill's alpha and keeps any other fill as it is given; every Color here has
        /// an alpha to drop.
        /// </summary>
        public static Color LeaderColor(Color fill) => new Color(fill.r, fill.g, fill.b, 1);

        /// <summary>
        /// The hub's fill, top to bottom: HUB.COLOR at alpha HUB.FAR at its far (top) edge to the rows' normal
        /// <paramref name="fill"/>, its own alpha dropped, at alpha HUB.NEAR at its near (bottom) edge. The runtime falls
        /// back to HUB.COLOR at both ends for a fill that isn't a hex colour; every Color here counts.
        /// </summary>
        public static (Color Far, Color Near) HubFill(Color fill) =>
            (WithAlpha(HubColor, WHEEL.HUB.FAR), WithAlpha(fill, WHEEL.HUB.NEAR));

        /// <summary>
        /// The hub on <paramref name="g"/>: the box of the inner edge's ellipse about the hub's centre (Cx, Hy), squashed
        /// to TILT, which <see cref="HubFill"/> fills.
        /// </summary>
        public static Rect HubRect(WheelGeometry g)
        {
            double r = g.Inner;
            return Box(Px3(g.Cx - r), Px3(g.Hy - WHEEL.TILT * r), Px3(2 * r), Px3(2 * WHEEL.TILT * r));
        }

        /// <summary>
        /// The back on <paramref name="g"/>, under everything else of the wheel: the box of the outer edge's ellipse about
        /// the ring's centre (Cx, Cy), squashed to TILT and grown by EDGE.WIDTH on every side. It is the border box of an
        /// EDGE.WIDTH wide line drawn inward, as the runtime draws it, so the line lies just outside the ring, and the
        /// fill stops at the line (<see cref="BackLine"/>).
        /// </summary>
        public static Rect BackRect(WheelGeometry g)
        {
            double w = WHEEL.EDGE.WIDTH, r = g.Outer;
            return Box(Px3(g.Cx - r - w), Px3(g.Cy - WHEEL.TILT * r - w), Px3(2 * (r + w)), Px3(2 * (WHEEL.TILT * r + w)));
        }

        /// <summary>
        /// One of the ring's two rims on <paramref name="g"/>, its <paramref name="edge"/> "outer" or "inner": the box of
        /// that edge's ellipse, the outer about the ring's centre (Cx, Cy) and the inner about the hub's (Cx, Hy),
        /// squashed to TILT. It is the border box of a RIM wide line drawn inward, as the runtime draws it, so the line's
        /// outer edge lies on the ellipse and the line just inside it, never centred on it.
        /// </summary>
        public static Rect RimRect(WheelGeometry g, string edge)
        {
            double r, y;
            switch (edge)
            {
                case "outer": r = g.Outer; y = g.Cy; break;
                case "inner": r = g.Inner; y = g.Hy; break;
                default: throw new ArgumentException("A rim's edge is \"outer\" or \"inner\", not \"" + edge + "\"", nameof(edge));
            }
            return Box(Px3(g.Cx - r), Px3(y - WHEEL.TILT * r), Px3(2 * r), Px3(2 * WHEEL.TILT * r));
        }

        /// <summary>
        /// The pointer's arrow on <paramref name="g"/>: its square box, centred on the hub's centre (Cx, Hy). The runtime
        /// turns the box about its centre, outermost first: squashed to TILT, rotated to the <see cref="PointerTurn"/>
        /// angle, slid out by <see cref="PointerOut"/> (none at rest) and scaled by 1 out, IN_SCALE at rest. It shows the
        /// arrow at full strength out and hides it at rest.
        /// </summary>
        public static Rect PointerBox(WheelGeometry g)
        {
            double r = g.Outer, h = WHEEL_POINTER.BOX * r;
            return Box(Px3(g.Cx - h), Px3(g.Hy - h), Px3(2 * h), Px3(2 * h));
        }

        /// <summary>
        /// The pointer's arrowhead on <paramref name="g"/>, pointing right: its outline in <see cref="PointerBox"/>, the
        /// tip, a back corner, the notch and the other back corner.
        /// </summary>
        public static Vector2[] PointerPoints(WheelGeometry g)
        {
            double r = g.Outer, h = WHEEL_POINTER.BOX * r;
            return WHEEL_POINTER.POINTS.Select(p => new Vector2((float)Px3(h + p.X * r), (float)Px3(h + p.Y * r))).ToArray();
        }

        /// <summary>
        /// How far the arrow slides out of the hub on <paramref name="g"/> along its angle, in the ring's plane before
        /// the tilt squashes it: about OUT outer radii. The runtime writes it as a percent of the arrow's box, rounded to
        /// a thousandth, so it is that percent of <see cref="PointerBox"/>'s width.
        /// </summary>
        public static float PointerOut(WheelGeometry g)
        {
            var percent = Px3(WHEEL_POINTER.OUT / (2 * WHEEL_POINTER.BOX) * 100);
            return (float)(percent / 100 * PointerBox(g).width);
        }

        /// <summary>
        /// The pointer's rest circle on <paramref name="g"/>: the box of its ellipse round the hub's centre (Cx, Hy),
        /// squashed to TILT as the ring is. At rest the runtime shows it whole at REST_OPACITY; while the arrow is out it
        /// shrinks it to IN_SCALE about its centre and fades it out.
        /// </summary>
        public static Rect PointerCircleRect(WheelGeometry g)
        {
            var c = WHEEL_POINTER.CIRCLE * g.Outer;
            return Box(Px3(g.Cx - c), Px3(g.Hy - WHEEL.TILT * c), Px3(2 * c), Px3(2 * WHEEL.TILT * c));
        }

        /// <summary>
        /// A section's shade on <paramref name="g"/>, over the whole of <paramref name="shapeBox"/>, a slot's segment's or
        /// a stretch's box: the Dark shadow, black and centred on the hub's centre, painted over the Light, white and
        /// centred on the ring's. Both centres are from the box's corner, so every section shades as one ring. It is the
        /// same in every state.
        /// </summary>
        public static WheelShade Shade(WheelGeometry g, Rect shapeBox)
        {
            var d = WHEEL.SHADE.DARK_TO * g.Inner;
            var x = (float)Px3(g.Cx - (double)shapeBox.x);
            double by = shapeBox.y;
            var dark = new WheelGradient(
                new Vector2(x, (float)Px3(g.Hy - by)),
                new Vector2((float)Px3(d), (float)Px3(WHEEL.TILT * d)),
                new[] { ((float)(Px3(100 / WHEEL.SHADE.DARK_TO) / 100), (float)Px3(WHEEL.SHADE.DARK)), (1f, 0f) });
            var light = new WheelGradient(
                new Vector2(x, (float)Px3(g.Cy - by)),
                new Vector2((float)Px3(g.Outer), (float)Px3(WHEEL.TILT * g.Outer)),
                new[] { ((float)(Px3(WHEEL.SHADE.LIGHT_FROM * 100) / 100), 0f), (1f, (float)Px3(WHEEL.SHADE.LIGHT)) });
            return new WheelShade(dark, light);
        }

        /// <summary>
        /// <paramref name="shape"/>'s outline on the widget, a slot's segment, a stretch, a leader line, its edge or a shape
        /// taking the pointer: its points moved to its box's place, as the runtime places the shape at its box and clips
        /// it to its outline.
        /// </summary>
        public static Vector2[] Placed(WheelShape shape) => shape.Points.Select(p => p + shape.Box.position).ToArray();

        /// <summary>
        /// A slot's label's box for a text <paramref name="height"/> tall: from its X across its Width, centred on its Y,
        /// as the runtime's translateY(-50%) centres it.
        /// </summary>
        public static Rect LabelRect(WheelLabel label, float height) =>
            new Rect(label.X, label.Y - height / 2f, label.Width, height);

        /// <summary>
        /// The <paramref name="edge"/> rim's line on <paramref name="g"/>, "outer" or "inner": the ring between the
        /// ellipse of <see cref="RimRect"/> and one RIM inside it, as a border drawn inward lies, both about Centre.
        /// </summary>
        public static (Vector2 Centre, Vector2 Outer, Vector2 Inner) RimLine(WheelGeometry g, string edge)
        {
            var box = RimRect(g, edge);
            var outer = box.size / 2f;
            return (box.center, outer, outer - Vector2.one * (float)WHEEL.RIM);
        }

        /// <summary>
        /// The back's line on <paramref name="g"/>: the ring between the ellipse of <see cref="BackRect"/> and one
        /// EDGE.WIDTH inside it, both about Centre. The back's fill is the inner ellipse.
        /// </summary>
        public static (Vector2 Centre, Vector2 Outer, Vector2 Inner) BackLine(WheelGeometry g)
        {
            var box = BackRect(g);
            var outer = box.size / 2f;
            return (box.center, outer, outer - Vector2.one * (float)WHEEL.EDGE.WIDTH);
        }

        /// <summary>
        /// The arrow out (<paramref name="active"/>) or at rest on <paramref name="g"/>: how far it is slid out along its
        /// angle (<see cref="PointerOut"/> or none), its scale (1 or IN_SCALE) and its opacity (1 or 0).
        /// </summary>
        public static (float Out, float Scale, float Opacity) PointerArrow(WheelGeometry g, bool active) =>
            active ? (PointerOut(g), 1f, 1f) : (0f, (float)WHEEL_POINTER.IN_SCALE, 0f);

        /// <summary>
        /// The rest circle while the arrow is out (<paramref name="active"/>), shrunk to IN_SCALE about the hub and gone,
        /// else whole at REST_OPACITY.
        /// </summary>
        public static (float Scale, float Opacity) PointerCircle(bool active) =>
            active ? ((float)WHEEL_POINTER.IN_SCALE, 0f) : (1f, (float)WHEEL_POINTER.REST_OPACITY);

        /// <summary>
        /// <paramref name="point"/>, a point in <see cref="PointerBox"/> such as one of <see cref="PointerPoints"/>, on the
        /// widget once the runtime's chain turns the box about its centre: scaleY(TILT) rotate(<paramref name="angle"/>)
        /// translateX(<paramref name="distance"/>) scale(<paramref name="scale"/>), the last applied first.
        /// </summary>
        public static Vector2 PointerChain(WheelGeometry g, Vector2 point, float angle, float distance, float scale)
        {
            var box = PointerBox(g);
            double x = (point.x - box.width / 2.0) * scale + distance;
            double y = (point.y - box.height / 2.0) * scale;
            double rad = angle * Math.PI / 180;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            return new Vector2((float)(box.center.x + x * cos - y * sin), (float)(box.center.y + WHEEL.TILT * (x * sin + y * cos)));
        }

        // To a thousandth, half up as JavaScript's Math.round rounds, where Math.Round takes a half to even or away from
        // zero.
        private static double Px3(double v) => Math.Floor(v * 1000 + 0.5) / 1000;

        private static Rect Box(double x, double y, double width, double height) =>
            new Rect((float)x, (float)y, (float)width, (float)height);

        private static Color WithAlpha(Color color, double alpha) => new Color(color.r, color.g, color.b, (float)alpha);

        private static byte HexByte(string hex, int at) =>
            byte.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        // A side's slots for the options it holds: one uses its middle, two the top and bottom, three all.
        private static string[] Side(int count)
        {
            switch (count)
            {
                case 1: return new[] { "middle" };
                case 2: return new[] { "top", "bottom" };
                case 3: return new[] { "top", "middle", "bottom" };
                default: return Array.Empty<string>();
            }
        }

        // A section of the ring, a slot's segment or a stretch, over its angles less half the gap at both ends: along the
        // outer arc about the ring's centre (cx, cy) and back along the inner one about the hub's (cx, hy), each squashed
        // to TILT.
        private static WheelShape Section(double cx, double cy, double hy, double outer, double inner, (double From, double To) angles)
        {
            var a0 = angles.From + WHEEL.GAP_DEG / 2;
            var a1 = angles.To - WHEEL.GAP_DEG / 2;
            var outline = new List<(double X, double Y)>();
            Arc(outline, cx, cy, outer, a0, a1);
            Arc(outline, cx, hy, inner, a1, a0);
            return Shape(outline);
        }

        // ARC_POINTS points from one angle to the other, in degrees, along the ellipse of radius r about (cx, y), squashed
        // to TILT.
        private static void Arc(List<(double X, double Y)> outline, double cx, double y, double r, double from, double to)
        {
            const int n = WHEEL.ARC_POINTS;
            for (var i = 0; i < n; i++)
            {
                var rad = (from + (to - from) * i / (n - 1)) * Math.PI / 180;
                outline.Add((Px3(cx + r * Math.Cos(rad)), Px3(y + WHEEL.TILT * r * Math.Sin(rad))));
            }
        }

        // A shape on the wheel from its outline's points on the widget: their bounding box and the outline in that box.
        private static WheelShape Shape(IReadOnlyList<(double X, double Y)> outline)
        {
            double left = outline.Min(p => p.X), top = outline.Min(p => p.Y);
            double right = outline.Max(p => p.X), bottom = outline.Max(p => p.Y);
            var points = outline.Select(p => new Vector2((float)Px3(p.X - left), (float)Px3(p.Y - top))).ToArray();
            return new WheelShape(Box(left, top, Px3(right - left), Px3(bottom - top)), points);
        }

        // The unit direction from point a to point b, or along side (1 right, -1 left) where they meet.
        private static (double X, double Y) Direction((double X, double Y) a, (double X, double Y) b, int side)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
            return length == 0 ? (side, 0.0) : (dx / length, dy / length);
        }

        // A leader line on the side (1 right, -1 left) from s to its bend b and on to its end e: the outline of a line
        // 2 h wide, h along each step's normal n at its ends, and mitred at the bend by h (n1 + n2) / (1 + n1 . n2). A
        // leader never turns back on itself, so that never divides by 0.
        private static WheelShape Leader((double X, double Y) s, (double X, double Y) b, (double X, double Y) e, int side, double h)
        {
            var d1 = Direction(s, b, side);
            var d2 = Direction(b, e, side);
            var n1 = (X: -d1.Y, Y: d1.X);
            var n2 = (X: -d2.Y, Y: d2.X);
            var k = h / (1 + n1.X * n2.X + n1.Y * n2.Y);
            var m = (X: k * (n1.X + n2.X), Y: k * (n1.Y + n2.Y));
            var outline = new[]
            {
                (X: s.X + h * n1.X, Y: s.Y + h * n1.Y),
                (X: b.X + m.X, Y: b.Y + m.Y),
                (X: e.X + h * n2.X, Y: e.Y + h * n2.Y),
                (X: e.X - h * n2.X, Y: e.Y - h * n2.Y),
                (X: b.X - m.X, Y: b.Y - m.Y),
                (X: s.X - h * n1.X, Y: s.Y - h * n1.Y),
            };
            return Shape(outline.Select(p => (Px3(p.X), Px3(p.Y))).ToList());
        }

        /// <summary>A shape on the wheel: the bounding box of its outline on the widget and the outline in that box.</summary>
        public class WheelShape
        {
            public WheelShape(Rect box, Vector2[] points)
            {
                Box = box;
                Points = points;
            }

            /// <summary>The bounding box on the widget, from its top left with y down.</summary>
            public Rect Box { get; }

            /// <summary>The outline in <see cref="Box"/>, from the box's top left.</summary>
            public Vector2[] Points { get; }
        }

        /// <summary>
        /// A slot's segment, along the outer arc about the ring's centre and back along the inner one about the hub's,
        /// with its label, the leader line from the segment to the label, that line's dark edge and the two shapes that
        /// draw nothing and take the pointer for the slot's option.
        /// </summary>
        public sealed class WheelPart : WheelShape
        {
            public WheelPart(Rect box, Vector2[] points, WheelLabel label, WheelShape leader, WheelShape edge,
                WheelShape hubHit, WheelShape leaderHit) : base(box, points)
            {
                Label = label;
                Leader = leader;
                Edge = edge;
                HubHit = hubHit;
                LeaderHit = leaderHit;
            }

            public WheelLabel Label { get; }

            public WheelShape Leader { get; }

            /// <summary>
            /// The leader's dark edge, drawn under it: the same line EDGE.WIDTH wider on each side and EDGE.WIDTH longer
            /// at its end, from the same start and bend.
            /// </summary>
            public WheelShape Edge { get; }

            /// <summary>
            /// The slot's share of the hub, taking the pointer for its option: the hub's centre (Cx, Hy), then the
            /// ARC_POINTS points of the inner arc about it over the slot's angles less half the gap at each end, first
            /// angle to last. It and the segment make one wedge from the hub's centre to the ring's outer edge.
            /// </summary>
            public WheelShape HubHit { get; }

            /// <summary>
            /// A band LEADER.HIT wide along the leader line, from the same start and bend, running on across the gap to
            /// the label's edge, taking the pointer for the slot's option.
            /// </summary>
            public WheelShape LeaderHit { get; }
        }

        /// <summary>
        /// A slot's label: from X, its left edge, across Width, its text aligned as Align says ("left" or "right"). Y is
        /// its vertical centre, since the runtime centres a label on it, so a label of more lines grows up and down.
        /// </summary>
        public sealed class WheelLabel
        {
            public WheelLabel(float x, float y, float width, string align)
            {
                X = x;
                Y = y;
                Width = width;
                Align = align;
            }

            public float X { get; }

            public float Y { get; }

            public float Width { get; }

            public string Align { get; }
        }

        /// <summary>
        /// The wheel in one widget: the ring's centre (Cx, Cy), the raised hub's centre's y (Hy), the two radii, the six
        /// slots by name and the top and bottom stretches by name.
        /// </summary>
        public sealed class WheelGeometry
        {
            public WheelGeometry(float cx, float cy, float hy, float outer, float inner,
                IReadOnlyDictionary<string, WheelPart> slots, IReadOnlyDictionary<string, WheelShape> stretches)
            {
                Cx = cx;
                Cy = cy;
                Hy = hy;
                Outer = outer;
                Inner = inner;
                Slots = slots;
                Stretches = stretches;
            }

            public float Cx { get; }

            public float Cy { get; }

            public float Hy { get; }

            public float Outer { get; }

            public float Inner { get; }

            public IReadOnlyDictionary<string, WheelPart> Slots { get; }

            public IReadOnlyDictionary<string, WheelShape> Stretches { get; }
        }

        /// <summary>A section's shade: the Dark shadow painted over the Light.</summary>
        public sealed class WheelShade
        {
            public WheelShade(WheelGradient dark, WheelGradient light)
            {
                Dark = dark;
                Light = light;
            }

            public WheelGradient Dark { get; }

            public WheelGradient Light { get; }
        }

        /// <summary>
        /// One radial gradient of a shade: its ellipse's centre (At, from the section's box's corner) and radii, and its
        /// stops, each an offset from 0 at the centre to 1 on the ellipse and an alpha. Inside its first stop it keeps
        /// that stop's alpha; past its last it keeps the last one's.
        /// </summary>
        public sealed class WheelGradient
        {
            public WheelGradient(Vector2 at, Vector2 radii, (float Offset, float Alpha)[] stops)
            {
                At = at;
                Radii = radii;
                Stops = stops;
            }

            public Vector2 At { get; }

            public Vector2 Radii { get; }

            public (float Offset, float Alpha)[] Stops { get; }
        }
    }
}
