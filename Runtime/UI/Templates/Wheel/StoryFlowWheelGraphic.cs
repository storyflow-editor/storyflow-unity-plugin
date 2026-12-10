using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Dialogue Wheel's ring, the Wheel part of the StoryFlowDialogueWheel prefab: up to six options on the segments
    /// of a ring lying tilted back around a raised hub, each with a leader line out to its label, and in the hub a
    /// pointer that turns to the highlighted option. <see cref="StoryFlowDialogueWheelUI"/> gives it the options
    /// (<see cref="ShowOptions"/>) and the highlight (<see cref="Highlight"/>).
    /// </summary>
    /// <remarks>
    /// <para>Every point, box, angle and pointer transform comes from <see cref="StoryFlowWheelLayout"/>, the port of
    /// StoryFlow Editor's runtime-layout.js, for this Graphic's size and <see cref="labelGap"/>. Every colour is a field
    /// below, except two that follow others as in StoryFlow Editor: the rims are drawn in the normal fill and the
    /// pointer in the hover text colour.</para>
    /// <para>The mesh paints in the order StoryFlow Editor paints the parts: the back, its fill and then the line round
    /// it, which keep the ring readable over a light scene; each option's segment, its shade, its leader's dark edge and
    /// its leader; the slots no option takes and the two stretches that close the ring, each with its shade; the hub; the
    /// outer rim, then the inner one; the pointer's rest circle, then its arrow. Gradients are vertex colours, so the
    /// mesh is cut at their stops and into steps fine enough that no curved edge strays half a du.</para>
    /// <para>The back and the leaders' edges wear <see cref="backFill"/> and <see cref="edgeColor"/>, the same in every
    /// state. Their defaults are StoryFlow Editor's, so a wheel saved before they were added draws them too.</para>
    /// <para>Each option is the Option1 to Option6 child in <see cref="options"/>: a <see cref="StoryFlowWheelOption"/>
    /// placed at its segment's box with the option's <see cref="StoryFlowTemplateOptionButton"/>, and its label as a
    /// child, placed at the label's anchor. Besides its segment and its label, the option takes the pointer on its share of
    /// the hub and on a band along its leader line, which draw nothing. An option's segment, leader and label wear the colours of its button's
    /// <see cref="StoryFlowTemplateOptionButton.Look"/>: the highlighted option looks hovered.</para>
    /// <para>The pointer follows the highlight. From rest it slides out of the hub to the highlighted option; out already,
    /// it turns there the short way round; both take TURN_MS on the template's options curve. From rest onto another
    /// angle it first faces the option at once, with no sweep. It goes back to rest REST_DELAY_MS after the highlight
    /// goes, unless another option is highlighted first. A new line's wheel starts at rest at angle 0.</para>
    /// </remarks>
    [RequireComponent(typeof(CanvasRenderer))]
    public class StoryFlowWheelGraphic : MaskableGraphic
    {
        // Steps across each stretch of a shade between two of its stops, from a section's inner arc to its outer one.
        private const int ShadeSteps = 4;
        // Steps down the hub's gradient, and points round each rim and the rest circle.
        private const int HubSteps = 32;
        private const int EllipsePoints = 96;

        [Header("Fills")]
        [Tooltip("An option's segment at rest. The rims are drawn in it too.")]
        public Color normalFill = new Color32(0x82, 0x91, 0xa2, 0x8c);

        [Tooltip("The highlighted option's segment.")]
        public Color hoverFill = new Color32(0xff, 0x8a, 0x1f, 0xd9);

        [Tooltip("A pressed option's segment.")]
        public Color pressedFill = new Color32(0xff, 0x8a, 0x1f, 0xd9);

        [Tooltip("A disabled option's segment, the slots no option takes and the two stretches that close the ring.")]
        public Color disabledFill = new Color32(0x82, 0x91, 0xa2, 0x33);

        [Header("Shade")]
        [Tooltip("The light over every section, brightest at the ring's outer edge.")]
        public Color shadeLight = Color.white;

        [Tooltip("The shadow over every section, darkest at the hub's edge.")]
        public Color shadeDark = Color.black;

        [Header("Back")]
        [Tooltip("The back under the whole ring and its hub, inside the ring's outer edge.")]
        public Color backFill = StoryFlowWheelLayout.BackColor;

        [Tooltip("The line round the back, just outside the ring, and the edge along each leader line, in every state.")]
        public Color edgeColor = StoryFlowWheelLayout.EdgeColor;

        [Header("Hub")]
        [Tooltip("The hub's far (top) edge.")]
        public Color hubFar = new Color32(0x07, 0x09, 0x0c, 0xc7);

        [Tooltip("The hub's near (bottom) edge.")]
        public Color hubNear = new Color32(0x82, 0x91, 0xa2, 0x42);

        [Header("Leaders")]
        [Tooltip("An option's leader line at rest.")]
        public Color normalLeader = new Color32(0x82, 0x91, 0xa2, 0xff);

        [Tooltip("The highlighted option's leader line.")]
        public Color hoverLeader = new Color32(0xff, 0x8a, 0x1f, 0xff);

        [Tooltip("A pressed option's leader line.")]
        public Color pressedLeader = new Color32(0xff, 0x8a, 0x1f, 0xff);

        [Tooltip("A disabled option's leader line.")]
        public Color disabledLeader = new Color32(0x82, 0x91, 0xa2, 0xff);

        [Header("Labels")]
        [Tooltip("An option's label at rest.")]
        public Color normalText = new Color32(0xfc, 0xfd, 0xfe, 0xff);

        [Tooltip("The highlighted option's label. The pointer is drawn in it too.")]
        public Color hoverText = new Color32(0xff, 0x8a, 0x1f, 0xff);

        [Tooltip("A pressed option's label.")]
        public Color pressedText = new Color32(0xff, 0x8a, 0x1f, 0xff);

        [Tooltip("A disabled option's label.")]
        public Color disabledText = new Color32(0xfc, 0xfd, 0xfe, 0x80);

        [Header("Options")]
        [Tooltip("The space between a leader line's end and its label, in du.")]
        public float labelGap = 16f;

        [Tooltip("Option1 to Option6, each at its segment with its label under it, in option order.")]
        public StoryFlowWheelOption[] options = new StoryFlowWheelOption[6];

        private static readonly string[] AllSlots = StoryFlowWheelLayout.Slots(6);

        private StoryFlowTemplateOptionButton[] buttons = Array.Empty<StoryFlowTemplateOptionButton>();
        private readonly List<StoryFlowTemplateOptionButton> shownButtons = new List<StoryFlowTemplateOptionButton>(6);
        private StoryFlowWheelLayout.WheelGeometry geometry;
        private Vector2 geometrySize;
        private float geometryGap;

        // The pointer: the angle its next turn starts from, left unwrapped, and whether it is out; then as drawn, its
        // angle and how far it is out (0 at rest, 1 out); its motion, if one runs; and when a rest is due, if one is.
        private float pointerTarget;
        private bool pointerOut;
        private float angle;
        private float slide;
        private float fromAngle, fromSlide, toAngle, toSlide;
        private float motionStart = -1f;
        private float restAt = -1f;

        /// <summary>The curve the pointer's motion eases by, the template's options curve. Linear when none.</summary>
        internal AnimationCurve TurnCurve { get; set; }

        /// <summary>The pointer's angle as drawn, in degrees, 0 pointing right and y down, left unwrapped.</summary>
        public float PointerAngle => angle;

        /// <summary>How far the pointer is out of the hub as drawn: 0 at rest, 1 out at its option.</summary>
        public float PointerSlide => slide;

        /// <summary>Whether the pointer moves or a rest is still to come.</summary>
        public bool Moving => isActiveAndEnabled && (motionStart >= 0f || restAt >= 0f);

        /// <summary>The buttons of the options on the ring, Option1 first.</summary>
        public IReadOnlyList<StoryFlowTemplateOptionButton> Buttons
        {
            get
            {
                shownButtons.Clear();
                var all = ButtonsOf();
                int shown = Shown();
                for (int i = 0; i < all.Length && i < shown; i++) shownButtons.Add(all[i]);
                return shownButtons;
            }
        }

        // =====================================================================
        // The options and the highlight
        // =====================================================================

        /// <summary>
        /// Puts <paramref name="texts"/>, one option each, on the slots <see cref="StoryFlowWheelLayout.Slots"/> gives
        /// for their count: none for none, and none for seven or more, which the template lists instead. With
        /// <paramref name="fresh"/>, for a new or restored line, the pointer starts at rest at angle 0.
        /// </summary>
        public void ShowOptions(IReadOnlyList<string> texts, bool fresh)
        {
            int count = texts != null && StoryFlowWheelLayout.Slots(texts.Count) != null ? texts.Count : 0;
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                if (option == null) continue;
                bool used = i < count;
                // Shown first: a label that has never woken loads TextMeshPro's default settings over these as it wakes.
                option.gameObject.SetActive(used);
                if (!used || option.label == null) continue;
                option.label.richText = false;
                option.label.parseCtrlCharacters = false;
                option.label.text = texts[i];
            }
            if (fresh) RestNow();
            Arrange(true);
            Paint();
        }

        /// <summary>
        /// Turns the pointer to the option at <paramref name="index"/>, or sends it back to rest a moment after the
        /// highlight goes when it is -1 or past the options.
        /// </summary>
        public void Highlight(int index)
        {
            var slots = StoryFlowWheelLayout.Slots(Shown());
            if (index < 0 || index >= slots.Length) RestLater();
            else PointAt(StoryFlowWheelLayout.SlotAngle(slots[index]));
        }

        /// <summary>
        /// Converts the four fills and the hub's two edges for a Linear project, over <paramref name="backdrop"/>, and
        /// the back's fill and the dark edge as shades over whatever scene lies behind the Wheel.
        /// </summary>
        internal void MatchLinearFills(Color backdrop)
        {
            normalFill = StoryFlowTemplateColor.LinearMatch(normalFill, backdrop);
            hoverFill = StoryFlowTemplateColor.LinearMatch(hoverFill, backdrop);
            pressedFill = StoryFlowTemplateColor.LinearMatch(pressedFill, backdrop);
            disabledFill = StoryFlowTemplateColor.LinearMatch(disabledFill, backdrop);
            hubFar = StoryFlowTemplateColor.LinearMatch(hubFar, backdrop);
            hubNear = StoryFlowTemplateColor.LinearMatch(hubNear, backdrop);
            backFill = StoryFlowTemplateColor.LinearShade(backFill);
            edgeColor = StoryFlowTemplateColor.LinearShade(edgeColor);
            SetVerticesDirty();
        }

        // How many options the ring shows: the active ones, Option1 on.
        private int Shown()
        {
            int count = 0;
            while (count < options.Length && options[count] != null && options[count].gameObject.activeSelf) count++;
            return count;
        }

        private StoryFlowTemplateOptionButton[] ButtonsOf()
        {
            if (buttons.Length == options.Length) return buttons;
            buttons = new StoryFlowTemplateOptionButton[options.Length];
            for (int i = 0; i < options.Length; i++)
                buttons[i] = options[i] != null ? options[i].GetComponent<StoryFlowTemplateOptionButton>() : null;
            return buttons;
        }

        private StoryFlowButtonLook LookOf(int index)
        {
            var all = ButtonsOf();
            return index < all.Length && all[index] != null ? all[index].Look : StoryFlowButtonLook.Normal;
        }

        // =====================================================================
        // Unity
        // =====================================================================

        protected override void OnEnable()
        {
            base.OnEnable();
            foreach (var button in ButtonsOf())
                if (button != null) button.LookChanged += OnLookChanged;
            if (!Application.isPlaying) return;
            Arrange(true);
            Paint();
        }

        protected override void OnDisable()
        {
            foreach (var button in ButtonsOf())
                if (button != null) button.LookChanged -= OnLookChanged;
            // A ring put away ends its motion where it was going: at rest if a rest was due.
            if (restAt >= 0f)
            {
                pointerOut = false;
                angle = pointerTarget;
                slide = 0f;
            }
            else if (motionStart >= 0f)
            {
                angle = toAngle;
                slide = toSlide;
            }
            restAt = -1f;
            motionStart = -1f;
            base.OnDisable();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            if (isActiveAndEnabled && Application.isPlaying) Arrange(false);
        }

        protected virtual void Update()
        {
            float now = Time.unscaledTime;
            if (restAt >= 0f && now >= restAt)
            {
                // The rest starts when it was due, so a late frame doesn't hold the pointer out longer.
                float due = restAt;
                restAt = -1f;
                pointerOut = false;
                Move(pointerTarget, 0f, due);
            }
            if (motionStart < 0f) return;
            float t = (now - motionStart) / Ms(StoryFlowWheelLayout.WHEEL_POINTER.TURN_MS);
            if (t >= 1f)
            {
                angle = toAngle;
                slide = toSlide;
                motionStart = -1f;
            }
            else
            {
                float eased = TurnCurve != null ? TurnCurve.Evaluate(t) : t;
                angle = Mathf.LerpUnclamped(fromAngle, toAngle, eased);
                slide = Mathf.LerpUnclamped(fromSlide, toSlide, eased);
            }
            SetVerticesDirty();
        }

        private void OnLookChanged()
        {
            Paint();
            SetVerticesDirty();
        }

        // =====================================================================
        // Placing
        // =====================================================================

        // The wheel for this size and gap, computed again only when either changed.
        private StoryFlowWheelLayout.WheelGeometry Geometry()
        {
            var size = rectTransform.rect.size;
            if (geometry == null || size != geometrySize || !Mathf.Approximately(labelGap, geometryGap))
            {
                geometry = StoryFlowWheelLayout.Compute(size.x, size.y, labelGap);
                geometrySize = size;
                geometryGap = labelGap;
            }
            return geometry;
        }

        // Places each option at its segment's box with its shapes, and its label at its anchor: a right label left
        // aligned from its x, a left one right aligned up to its end, each centred on its y. With always, even when the
        // size is what it was.
        private void Arrange(bool always)
        {
            var size = rectTransform.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            if (!always && geometry != null && size == geometrySize) return;
            var g = Geometry();
            var slots = StoryFlowWheelLayout.Slots(Shown());
            for (int i = 0; i < slots.Length; i++)
            {
                var part = g.Slots[slots[i]];
                var option = options[i];
                var box = (RectTransform)option.transform;
                box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 1f);
                box.anchoredPosition = new Vector2(part.Box.x, -part.Box.y);
                box.sizeDelta = part.Box.size;
                option.Place(part);
                var label = option.label;
                if (label == null) continue;
                label.alignment = part.Label.Align == "left" ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                float height = label.GetPreferredValues(label.text, part.Label.Width, 0f).y;
                var at = StoryFlowWheelLayout.LabelRect(part.Label, height);
                var place = label.rectTransform;
                place.anchorMin = place.anchorMax = place.pivot = new Vector2(0f, 1f);
                place.anchoredPosition = new Vector2(at.x - part.Box.x, part.Box.y - at.y);
                place.sizeDelta = at.size;
            }
            SetVerticesDirty();
        }

        // Colours each shown option's label as its button looks. Out of Play Mode the labels keep their authored colour.
        private void Paint()
        {
            if (!Application.isPlaying) return;
            int shown = Shown();
            for (int i = 0; i < shown; i++)
                if (options[i].label != null) options[i].label.color = Pick(LookOf(i), normalText, hoverText, pressedText, disabledText);
        }

        private static Color Pick(StoryFlowButtonLook look, Color normal, Color hover, Color pressed, Color disabled)
        {
            switch (look)
            {
                case StoryFlowButtonLook.Hover: return hover;
                case StoryFlowButtonLook.Pressed: return pressed;
                case StoryFlowButtonLook.Disabled: return disabled;
                default: return normal;
            }
        }

        // =====================================================================
        // The pointer
        // =====================================================================

        // Out already, turns the pointer the short way round to target; at rest facing it, slides out; at rest facing
        // another angle, faces it at once and slides out.
        private void PointAt(float target)
        {
            restAt = -1f;
            float turn = StoryFlowWheelLayout.PointerTurn(pointerTarget, target);
            bool facing = Mathf.Approximately(turn, pointerTarget);
            if (pointerOut && facing) return;
            if (pointerOut || facing) pointerTarget = turn;
            else
            {
                pointerTarget = target;
                angle = target;
                slide = 0f;
            }
            pointerOut = true;
            Move(pointerTarget, 1f, Time.unscaledTime);
        }

        // Sends the pointer back to rest at its angle REST_DELAY_MS from now.
        private void RestLater()
        {
            restAt = -1f;
            if (pointerOut) restAt = Time.unscaledTime + Ms(StoryFlowWheelLayout.WHEEL_POINTER.REST_DELAY_MS);
        }

        // Puts the pointer at rest at angle 0 at once.
        private void RestNow()
        {
            restAt = -1f;
            motionStart = -1f;
            pointerTarget = 0f;
            pointerOut = false;
            angle = 0f;
            slide = 0f;
            SetVerticesDirty();
        }

        private void Move(float toward, float outward, float now)
        {
            fromAngle = angle;
            fromSlide = slide;
            toAngle = toward;
            toSlide = outward;
            motionStart = now;
            SetVerticesDirty();
        }

        private static float Ms(int milliseconds) => milliseconds / 1000f;

        // =====================================================================
        // Drawing
        // =====================================================================

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;
            var g = Geometry();
            var slots = StoryFlowWheelLayout.Slots(Shown());
            if (slots.Length == 0) return;
            var mesh = new Mesher(vh, rect, color);
            Back(mesh, StoryFlowWheelLayout.BackLine(g));
            for (int i = 0; i < slots.Length; i++)
            {
                var part = g.Slots[slots[i]];
                var look = LookOf(i);
                Section(mesh, g, part, Pick(look, normalFill, hoverFill, pressedFill, disabledFill));
                Leader(mesh, StoryFlowWheelLayout.Placed(part.Edge), edgeColor);
                Leader(mesh, StoryFlowWheelLayout.Placed(part.Leader), Pick(look, normalLeader, hoverLeader, pressedLeader, disabledLeader));
            }
            foreach (var slot in AllSlots)
                if (Array.IndexOf(slots, slot) < 0) Section(mesh, g, g.Slots[slot], disabledFill);
            Section(mesh, g, g.Stretches["top"], disabledFill);
            Section(mesh, g, g.Stretches["bottom"], disabledFill);
            Hub(mesh, StoryFlowWheelLayout.HubRect(g));
            Rim(mesh, StoryFlowWheelLayout.RimLine(g, "outer"), normalFill);
            Rim(mesh, StoryFlowWheelLayout.RimLine(g, "inner"), normalFill);
            Pointer(mesh, g);
        }

        // A segment or a stretch in fill, its shade over it: the light, then the shadow. The outline runs along the outer
        // arc and back along the inner one, so its points pair off into spokes across the section.
        private void Section(Mesher mesh, StoryFlowWheelLayout.WheelGeometry g, StoryFlowWheelLayout.WheelShape shape, Color fill)
        {
            var outline = StoryFlowWheelLayout.Placed(shape);
            int spokes = outline.Length / 2;
            for (int j = 0; j + 1 < spokes; j++)
                mesh.Quad(outline[j], outline[j + 1], outline[outline.Length - 2 - j], outline[outline.Length - 1 - j], fill, fill, fill, fill);
            var shade = StoryFlowWheelLayout.Shade(g, shape.Box);
            Shade(mesh, outline, shape.Box.position, shade.Light, shadeLight);
            Shade(mesh, outline, shape.Box.position, shade.Dark, shadeDark);
        }

        // One layer of a section's shade: ink at the alpha the layer's radial gradient has at each point of a mesh over the
        // section. Each spoke, from the inner arc to the outer one, is cut where the gradient crosses its stops and in
        // ShadeSteps between, so the vertex colours follow the ramp.
        private static void Shade(Mesher mesh, Vector2[] outline, Vector2 corner, StoryFlowWheelLayout.WheelGradient layer, Color ink)
        {
            int spokes = outline.Length / 2;
            var centre = corner + layer.At;
            var cuts = new float[layer.Stops.Length + 2];
            int rows = (cuts.Length - 1) * ShadeSteps + 1;
            var points = new Vector2[spokes, rows];
            var colors = new Color[spokes, rows];
            for (int j = 0; j < spokes; j++)
            {
                var outer = outline[j];
                var inner = outline[outline.Length - 1 - j];
                cuts[0] = 0f;
                for (int s = 0; s < layer.Stops.Length; s++) cuts[s + 1] = Crossing(inner, outer, centre, layer.Radii, layer.Stops[s].Offset);
                cuts[cuts.Length - 1] = 1f;
                Array.Sort(cuts);
                for (int r = 0; r < rows; r++)
                {
                    int cut = Math.Min(r / ShadeSteps, cuts.Length - 2);
                    float t = Mathf.Lerp(cuts[cut], cuts[cut + 1], (r - cut * ShadeSteps) / (float)ShadeSteps);
                    var point = Vector2.Lerp(inner, outer, t);
                    points[j, r] = point;
                    colors[j, r] = new Color(ink.r, ink.g, ink.b, ink.a * Ramp(layer, Reach(point, centre, layer.Radii)));
                }
            }
            for (int j = 0; j + 1 < spokes; j++)
            for (int r = 0; r + 1 < rows; r++)
                mesh.Quad(points[j, r], points[j, r + 1], points[j + 1, r + 1], points[j + 1, r],
                    colors[j, r], colors[j, r + 1], colors[j + 1, r + 1], colors[j + 1, r]);
        }

        // How far point lies towards the ellipse of radii about centre: 1 on it.
        private static float Reach(Vector2 point, Vector2 centre, Vector2 radii)
        {
            var d = point - centre;
            return new Vector2(d.x / radii.x, d.y / radii.y).magnitude;
        }

        // Where along the line from a to b the reach first equals offset, 0 or 1 when it never does between them.
        private static float Crossing(Vector2 a, Vector2 b, Vector2 centre, Vector2 radii, float offset)
        {
            var p = new Vector2((a.x - centre.x) / radii.x, (a.y - centre.y) / radii.y);
            var d = new Vector2((b.x - a.x) / radii.x, (b.y - a.y) / radii.y);
            float qa = Vector2.Dot(d, d), qb = 2f * Vector2.Dot(p, d), qc = Vector2.Dot(p, p) - offset * offset;
            float disc = qb * qb - 4f * qa * qc;
            if (qa > 0f && disc >= 0f)
            {
                float root = Mathf.Sqrt(disc);
                float near = (-qb - root) / (2f * qa), far = (-qb + root) / (2f * qa);
                if (near >= 0f && near <= 1f) return near;
                if (far >= 0f && far <= 1f) return far;
            }
            return qc >= 0f ? 0f : 1f;
        }

        // The layer's alpha at reach: its first stop's inside the first stop, its last one's past the last, and
        // straight between stops.
        private static float Ramp(StoryFlowWheelLayout.WheelGradient layer, float reach)
        {
            var stops = layer.Stops;
            if (reach <= stops[0].Offset) return stops[0].Alpha;
            for (int i = 1; i < stops.Length; i++)
                if (reach <= stops[i].Offset)
                    return Mathf.Lerp(stops[i - 1].Alpha, stops[i].Alpha, (reach - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset));
            return stops[stops.Length - 1].Alpha;
        }

        // The back: its fill, the inner ellipse of its line, then the line, the band out to the outer one. Both run
        // through the same points of the inner ellipse, so the two meet without overlapping.
        private void Back(Mesher mesh, (Vector2 Centre, Vector2 Outer, Vector2 Inner) line)
        {
            for (int i = 0; i < EllipsePoints; i++)
                mesh.Triangle(line.Centre, line.Centre + Vector2.Scale(Around(i), line.Inner), line.Centre + Vector2.Scale(Around(i + 1), line.Inner), backFill);
            Rim(mesh, line, edgeColor);
        }

        // A leader line or its edge: its outline is the two sides of a line bent once, start, bend, end, then back.
        private static void Leader(Mesher mesh, Vector2[] outline, Color ink)
        {
            mesh.Quad(outline[0], outline[1], outline[4], outline[5], ink, ink, ink, ink);
            mesh.Quad(outline[1], outline[2], outline[3], outline[4], ink, ink, ink, ink);
        }

        // The hub's ellipse, filled top to bottom from hubFar to hubNear, mixed premultiplied as a CSS gradient mixes.
        private void Hub(Mesher mesh, Rect box)
        {
            var centre = box.center;
            var radii = box.size / 2f;
            Vector2 left = default, right = default;
            Color previous = default;
            for (int i = 0; i <= HubSteps; i++)
            {
                float turn = Mathf.PI * i / HubSteps;
                float y = centre.y - radii.y * Mathf.Cos(turn);
                float half = radii.x * Mathf.Sin(turn);
                var nextLeft = new Vector2(centre.x - half, y);
                var nextRight = new Vector2(centre.x + half, y);
                var colour = Mix(hubFar, hubNear, (y - box.yMin) / box.height);
                if (i > 0) mesh.Quad(left, right, nextRight, nextLeft, previous, previous, colour, colour);
                left = nextLeft;
                right = nextRight;
                previous = colour;
            }
        }

        // The colour t of the way from a to b when they mix premultiplied.
        private static Color Mix(Color a, Color b, float t)
        {
            float alpha = Mathf.Lerp(a.a, b.a, t);
            if (alpha <= 0f) return Color.clear;
            return new Color(
                Mathf.Lerp(a.r * a.a, b.r * b.a, t) / alpha,
                Mathf.Lerp(a.g * a.a, b.g * b.a, t) / alpha,
                Mathf.Lerp(a.b * a.a, b.b * b.a, t) / alpha,
                alpha);
        }

        // A rim: the ring between its two ellipses.
        private static void Rim(Mesher mesh, (Vector2 Centre, Vector2 Outer, Vector2 Inner) line, Color ink)
        {
            for (int i = 0; i < EllipsePoints; i++)
            {
                var a = Around(i);
                var b = Around(i + 1);
                mesh.Quad(line.Centre + Vector2.Scale(a, line.Outer), line.Centre + Vector2.Scale(b, line.Outer),
                    line.Centre + Vector2.Scale(b, line.Inner), line.Centre + Vector2.Scale(a, line.Inner), ink, ink, ink, ink);
            }
        }

        private static Vector2 Around(int i)
        {
            float turn = 2f * Mathf.PI * i / EllipsePoints;
            return new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
        }

        // The pointer in the hover text colour: the rest circle, shrinking and fading as the arrow comes out, then the
        // arrow, turned to its angle and slid out along it in the ring's tilted plane.
        private void Pointer(Mesher mesh, StoryFlowWheelLayout.WheelGeometry g)
        {
            var ink = hoverText;
            var rest = StoryFlowWheelLayout.PointerCircle(false);
            var outward = StoryFlowWheelLayout.PointerCircle(true);
            float circleAlpha = Mathf.Lerp(rest.Opacity, outward.Opacity, slide);
            if (circleAlpha > 0f)
            {
                var circle = StoryFlowWheelLayout.PointerCircleRect(g);
                var radii = circle.size / 2f * Mathf.Lerp(rest.Scale, outward.Scale, slide);
                var fill = new Color(ink.r, ink.g, ink.b, ink.a * circleAlpha);
                for (int i = 0; i < EllipsePoints; i++)
                    mesh.Triangle(circle.center, circle.center + Vector2.Scale(Around(i), radii), circle.center + Vector2.Scale(Around(i + 1), radii), fill);
            }
            if (slide <= 0f) return;
            var home = StoryFlowWheelLayout.PointerArrow(g, false);
            var away = StoryFlowWheelLayout.PointerArrow(g, true);
            float distance = Mathf.Lerp(home.Out, away.Out, slide);
            float scale = Mathf.Lerp(home.Scale, away.Scale, slide);
            var arrow = new Color(ink.r, ink.g, ink.b, ink.a * Mathf.Lerp(home.Opacity, away.Opacity, slide));
            var points = StoryFlowWheelLayout.PointerPoints(g);
            var tip = StoryFlowWheelLayout.PointerChain(g, points[0], angle, distance, scale);
            var back = StoryFlowWheelLayout.PointerChain(g, points[1], angle, distance, scale);
            var notch = StoryFlowWheelLayout.PointerChain(g, points[2], angle, distance, scale);
            var other = StoryFlowWheelLayout.PointerChain(g, points[3], angle, distance, scale);
            mesh.Triangle(tip, back, notch, arrow);
            mesh.Triangle(tip, notch, other, arrow);
        }

        // Adds triangles to a VertexHelper from points on the wheel, from its top left with y down, tinted by the
        // Graphic's colour.
        private readonly struct Mesher
        {
            private readonly VertexHelper vh;
            private readonly Rect rect;
            private readonly Color tint;

            public Mesher(VertexHelper vh, Rect rect, Color tint)
            {
                this.vh = vh;
                this.rect = rect;
                this.tint = tint;
            }

            public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
            {
                int first = vh.currentVertCount;
                Vertex(a, ca);
                Vertex(b, cb);
                Vertex(c, cc);
                Vertex(d, cd);
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first, first + 2, first + 3);
            }

            public void Triangle(Vector2 a, Vector2 b, Vector2 c, Color ink)
            {
                int first = vh.currentVertCount;
                Vertex(a, ink);
                Vertex(b, ink);
                Vertex(c, ink);
                vh.AddTriangle(first, first + 1, first + 2);
            }

            private void Vertex(Vector2 point, Color ink)
            {
                vh.AddVert(new Vector3(rect.xMin + point.x, rect.yMax - point.y), ink * tint, Vector4.zero);
            }
        }
    }
}
