using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using InventaSketch.Core;

namespace InventaSketch.Modules.Robotics
{
    /// <summary>A joint of a predefined robot: parameter key, label, default value and the widest allowed range.</summary>
    internal sealed record JointDef(string Key, I18nText Label, double Default, double Min, double Max, bool Prismatic = false)
    {
        /// <summary>Short name in drawings (J1 / A1 for revolute axes, X/Y/Z for linear axes).</summary>
        public I18nText Short { get; init; } = new(Key.ToUpperInvariant());
        public string Unit => Prismatic ? "mm" : "°";
        public double Step => Prismatic ? 50 : 15;
    }

    /// <summary>Maps projected model millimetres into the object box with one uniform scale, centred.</summary>
    internal sealed class ArmScene
    {
        /// <summary>Margin on each side as a fraction of the box size.</summary>
        public const double Margin = 0.03;

        public ArmScene(Size2 size, Rect model)
        {
            W = Math.Max(size.W, 0.01);
            H = Math.Max(size.H, 0.01);
            S = Math.Min(W * (1 - 2 * Margin) / Math.Max(model.W, 1e-6), H * (1 - 2 * Margin) / Math.Max(model.H, 1e-6));
            C = model.Center;
            var m = Math.Min(W, H);
            R = Geo.Clamp(0.022 * m, 0.45, 1.6);
            TextSize = Geo.Clamp(0.045 * m, 1.0, 2.8);
        }

        public double W { get; }
        public double H { get; }
        /// <summary>Model to local scale.</summary>
        public double S { get; }
        public Vec2 C { get; }
        /// <summary>Schematic joint symbol radius (local mm).</summary>
        public double R { get; }
        public double TextSize { get; }
        public List<Primitive> Items { get; } = new();

        public Vec2 L(Vec2 model) => (model - C) * S;

        public void Add(Primitive p, string? tag = null) => Items.Add(tag is null ? p : p with { Tag = tag });
    }

    /// <summary>
    /// Predefined robot drawn by forward kinematics at its joint values ("j1" … in degrees, linear axes in mm). The 3D
    /// chain is projected orthographically into the side or top view, so the drawing is correct for any angles. The
    /// framing is computed from link lengths and joint limits only, so the robot does not move or rescale inside its box
    /// when the angles change (joint values are clamped to the limits). Parameters are optional; scaling changes Size.
    /// </summary>
    internal abstract class RobotArmType : ObjectType, IValueType, IValueLinks, IValueChecks
    {
        private readonly string _id;
        private readonly I18nText _name;
        private readonly string[] _keywords;
        private readonly IReadOnlyList<ViewDef> _views;
        private readonly double _design;
        private readonly bool _topFirst;

        /// <param name="design">Larger side (mm) of the default robot in the first view; the other view keeps the same scale.</param>
        /// <param name="side">Default box of the side view as <see cref="FittedSize"/> computes it (checked by a test). It is
        /// written down because computing it sweeps the robot through its motion, which took seconds at every start in
        /// WebAssembly.</param>
        /// <param name="top">Default box of the top view, likewise.</param>
        protected RobotArmType(string id, I18nText name, double design, Size2 side, Size2 top, bool topFirst, params string[] keywords)
        {
            _id = id; _name = name; _keywords = keywords; _design = design; _topFirst = topFirst;
            var s = RoboViews.SideView with { Size = side };
            var t = RoboViews.TopView with { Size = top };
            _views = topFirst ? new[] { t, s } : new[] { s, t };
        }

        /// <summary>Model rectangle of the default robot in a view, with optional parameter overrides.</summary>
        private Rect DefaultModel(string view, IReadOnlyDictionary<string, ParamValue>? ps)
        {
            var values = Parameters.Where(p => p.Default.HasValue).ToDictionary(p => p.Key, p => p.Default!.Value);
            if (ps is not null) foreach (var kv in ps) values[kv.Key] = kv.Value;
            var o = new SketchObject { Type = Id, View = view, Size = new Size2(1, 1), Params = values };
            return ModelRect(o, view);
        }

        /// <summary>
        /// Box that fits the default robot tightly, with optional parameter overrides (e.g. the envelope shown), at the scale
        /// of the default boxes. Slow (it sweeps the motion): the sizes of the views and library presets are written down.
        /// </summary>
        internal Size2 FittedSize(string view, IReadOnlyDictionary<string, ParamValue>? ps)
        {
            var first = DefaultModel(_topFirst ? RoboViews.Top : RoboViews.Side, null);
            var scale = _design / Math.Max(first.W, first.H) / (1 - 2 * ArmScene.Margin);
            var m = DefaultModel(view, ps);
            return new Size2(Math.Round(m.W * scale, 1), Math.Round(m.H * scale, 1));
        }

        public override string Id => _id;
        public override I18nText Name => _name;
        public override string Category => RoboCategories.Robots;
        public override IReadOnlyList<string> Keywords => _keywords;
        public override IReadOnlyList<ViewDef> Views => _views;
        public override Size2 DefaultSize => _views[0].Size!;
        public override bool PreferUniformScale => true;
        public override IReadOnlyList<string> Companions => new[]
        {
            "robot.gripper.parallel", "robot.gripper.vacuum", "robot.tool.torch", "robot.tool.changer", "robot.sensor.ft", "robot.frame.tcp",
            "robot.cell.pedestal", Track.TrackId, "robot.cell.conveyor",
        };

        // ------------------------------------------------------------------ values (RoboValues)

        public virtual IReadOnlyList<VarDef> Variables => RoboValues.ArmVars;
        public virtual IReadOnlyList<Relation> Relations => RoboValues.ArmRelations;
        public virtual IEnumerable<ValueCheck> ValueChecks => RoboValues.ArmChecks;
        public virtual IEnumerable<BoundRelation> ValueLinks(SketchObject o, RenderContext ctx) => RoboValues.ArmLinks(this, o, ctx);

        /// <summary>The robot offers the flange position from forward kinematics as values (x, y, z in the base frame).</summary>
        public virtual bool FlangeValues => true;

        /// <summary>
        /// Reach (model mm) from the geometry: the largest distance of the top-view reach envelope from the base axis; null
        /// for robots without one.
        /// </summary>
        public virtual double? ReachOf(SketchObject o)
        {
            var env = Envelope(o, RoboViews.Top, Q(o));
            if (env is null || env.Fill.Count == 0) return null;
            return env.Fill.Max(p => p.Length);
        }

        /// <summary>Largest distance (model mm) from the point the reach envelope describes (wrist centre, J4 axis) to the flange.</summary>
        protected virtual double EnvelopeToFlange(SketchObject o) => 0;

        /// <summary>
        /// True if a workpiece (port "grip") or a TCP marker on the same page and in the same view, nearer to this robot's base
        /// than to any other robot's, lies outside the reach envelope (as drawn) by more than the wrist and the docked tool
        /// length (plus 1 % of the envelope size).
        /// </summary>
        public bool TargetOutOfReach(SketchObject o, RenderContext ctx)
        {
            if (ctx.Registry is not { } reg || ctx.Doc.PageOf(o.Id) is not { } page) return false;
            var view = ViewOf(o);
            var s = SceneFor(o, out var pose, out var q);
            if (!pose.Ok || Envelope(o, view, q) is not { } env || env.Fill.Count < 3) return false;
            var objects = ctx.Doc.ObjectsOn(page).ToList();
            Vec2 BaseOf(SketchObject arm) => reg.PageAnchors(arm, ctx).First(a => a.Role == AnchorRole.Mount && a.Id == "base").P;
            var arms = objects.Where(x => x.Id != o.Id && reg.Type(x.Type) is RobotArmType t && t.ViewOf(x) == view).Select(BaseOf).ToList();
            var myBase = BaseOf(o);
            var chain = RoboValues.Chain(reg, ctx.Doc, o, ctx);
            var flange = reg.PageAnchors(o, ctx).First(a => a.Role == AnchorRole.Mount && a.Id == "flange").P;
            var tool = chain.Tcp is Vec2 tcp ? tcp.DistanceTo(flange) : 0;
            var b = Rect.FromPoints(env.Fill);
            var tol = EnvelopeToFlange(o) + tool / s.S + 0.01 * Math.Max(b.W, b.H);
            var inv = o.Matrix().Invert();
            foreach (var x in objects)
            {
                Vec2 at;
                if (x.Type == RoboValues.WorkpieceId && reg.Type(x.Type) is { } wt && wt.ViewOf(x) == view)
                    at = reg.PageAnchors(x, ctx).FirstOrDefault(a => a.Role == AnchorRole.Port && a.Id == "grip")?.P ?? new Vec2(x.Transform.X, x.Transform.Y);
                else if (x.Type == RoboValues.TcpMarkerId)
                    at = reg.PageAnchors(x, ctx).FirstOrDefault(a => a.Role == AnchorRole.Port && a.Id == "tcp")?.P ?? new Vec2(x.Transform.X, x.Transform.Y);
                else continue;
                var mine = at.DistanceTo(myBase);
                if (arms.Any(other => other.DistanceTo(at) < mine)) continue;
                var local = inv.Apply(at);
                var model = local * (1 / s.S) + s.C;
                if (Inside(env.Fill, model)) continue;
                if (DistanceToOutline(env.Fill, model) > tol) return true;
            }
            return false;
        }

        /// <summary>Even-odd point in polygon.</summary>
        private static bool Inside(IReadOnlyList<Vec2> poly, Vec2 p)
        {
            var inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vec2 a = poly[i], c = poly[j];
                if ((a.Y > p.Y) != (c.Y > p.Y) && p.X < (c.X - a.X) * (p.Y - a.Y) / (c.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        private static double DistanceToOutline(IReadOnlyList<Vec2> poly, Vec2 p)
        {
            var d = double.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                d = Math.Min(d, Geo.ClosestOnSegment(p, poly[j], poly[i]).Point.DistanceTo(p));
            return d;
        }

        public abstract IReadOnlyList<JointDef> Joints { get; }
        /// <summary>Link length parameters (mm).</summary>
        protected abstract IReadOnlyList<ParamDef> GeometryParams { get; }
        /// <summary>Joint limit parameters (advanced).</summary>
        protected virtual IReadOnlyList<ParamDef> LimitParams => Array.Empty<ParamDef>();
        /// <summary>Further parameters of a robot type (before the value parameters).</summary>
        protected virtual IReadOnlyList<ParamDef> ExtraParams => Array.Empty<ParamDef>();
        /// <summary>Joint swept by ghost positions, steps and the animation unless "motion" is set.</summary>
        protected abstract string DefaultMotion { get; }

        public static readonly ParamDef StyleParam = Pm.Choice("style", "Drawing", "Darstellung", "body",
                ("body", "Body outline", "Körperkontur"), ("schematic", "Kinematic schematic", "Kinematisches Schema"))
            .WithOptionIcons(v => v == "schematic" ? IconIds.Schematic : IconIds.Detailed);
        public static readonly ParamDef EnvelopeParam = Pm.Bool("envelope", "Show reach envelope", "Arbeitsraum zeigen", false);
        public static readonly ParamDef LabelsParam = Pm.Bool("labels", "Joint labels", "Achsbeschriftung", false);
        public static readonly ParamDef GhostsParam = Pm.Int("ghosts", "Ghost positions", "Zwischenlagen", 0, 0, 12);

        private ParamDef MotionParam => Pm.Choice("motion", "Moved joint (steps, ghosts, animation)", "Bewegte Achse (Schritte, Zwischenlagen, Animation)",
            DefaultMotion, Joints.Select(j => (j.Key, j.Short.En, j.Short.De ?? j.Short.En)).ToArray());

        public override IReadOnlyList<ParamDef> Parameters =>
            Joints.Select(j => Pm.Num(j.Key, j.Label.En, j.Label.De ?? j.Label.En, j.Default, j.Min, j.Max, j.Unit, j.Step / 3))
                .Concat(GeometryParams)
                .Concat(new[] { StyleParam, EnvelopeParam, LabelsParam, GhostsParam, MotionParam })
                .Concat(LimitParams)
                .Concat(ExtraParams)
                .Concat(RoboValues.ArmParams).ToList();

        /// <summary>Limits of a joint for this object (parameters may narrow or widen them within the joint's range).</summary>
        public virtual (double Min, double Max) Limit(SketchObject o, JointDef j) => (j.Min, j.Max);

        /// <summary>Joint values of the object, clamped to the limits.</summary>
        public double[] Q(SketchObject o) => Joints.Select(j =>
        {
            var (lo, hi) = Limit(o, j);
            return Geo.Clamp(o.Num(j.Key, j.Default), Math.Min(lo, hi), Math.Max(lo, hi));
        }).ToArray();

        public abstract ArmPose Pose(SketchObject o, double[] q);

        /// <summary>
        /// Framing in projected model coordinates: the current pose and every pose of the moved joint over its limits (other
        /// joints as they are), so ghost positions and animation frames share one framing and the base never moves while
        /// the moved joint turns. Sampled every 1/36 of the range and inflated by 2 % against the sagitta between samples.
        /// </summary>
        public Rect Frame(SketchObject o, string view, double[] q)
        {
            var j = MotionJoint(o);
            var idx = IndexOf(j);
            var (lo, hi) = Limit(o, j);
            var sweep = new Extent();
            const int n = 36;
            var qq = (double[])q.Clone();
            for (var k = 0; k <= n; k++)
            {
                qq[idx] = lo + (hi - lo) * k / n;
                var p = Pose(o, qq);
                if (p.Ok || !sweep.Any) p.AddTo(sweep, view);
            }
            var r = sweep.Rect;
            r = r.Inflate(0.02 * Math.Max(r.W, r.H));
            // The current pose lies within the inflated sweep (it only differs in the moved joint); the union is a safeguard.
            var now = new Extent();
            Pose(o, q).AddTo(now, view);
            return now.Any ? r.Union(now.Rect) : r;
        }

        /// <summary>Reach envelope in projected model coordinates (null if the type has none in this view).</summary>
        public abstract Area2? Envelope(SketchObject o, string view, double[] q);

        public bool IsSchematic(SketchObject o) => o.Str("style", "body") == "schematic";

        public int IndexOf(JointDef j)
        {
            for (var i = 0; i < Joints.Count; i++) if (Joints[i].Key == j.Key) return i;
            return -1;
        }

        public JointDef MotionJoint(SketchObject o)
        {
            var key = o.Str("motion", DefaultMotion);
            return Joints.FirstOrDefault(j => j.Key == key) ?? Joints.First(j => j.Key == DefaultMotion);
        }

        private readonly ConditionalWeakTable<IReadOnlyDictionary<string, ParamValue>, Dictionary<string, Rect>> _modelRects = new();

        /// <summary>
        /// Model rectangle mapped into the box: the frame and the envelope (when shown). It depends only on the parameters and
        /// the view. One edit asks for it several times and computing it takes tens of milliseconds in WebAssembly, so it is
        /// kept as long as the parameters are in use (edits replace the dictionary, they never change it).
        /// </summary>
        public Rect ModelRect(SketchObject o, string view)
        {
            var known = _modelRects.GetOrCreateValue(o.Params);
            lock (known)
            {
                if (!known.TryGetValue(view, out var r)) known[view] = r = FitModel(o, view, Q(o));
                return r;
            }
        }

        /// <summary>Computes <see cref="ModelRect"/> from the parameters and joint values.</summary>
        protected virtual Rect FitModel(SketchObject o, string view, double[] q)
        {
            var r = Frame(o, view, q);
            if (o.Flag("envelope", false) && Envelope(o, view, q) is { } env && env.Fill.Count > 0) r = r.Union(Rect.FromPoints(env.Points));
            return r;
        }

        public ArmScene SceneFor(SketchObject o, out ArmPose pose, out double[] q)
        {
            var view = ViewOf(o);
            q = Q(o);
            pose = Pose(o, q);
            return new ArmScene(o.Size, ModelRect(o, view));
        }

        public override IReadOnlyList<Primitive> Render(SketchObject o, RenderContext ctx)
        {
            var view = ViewOf(o);
            var s = SceneFor(o, out var pose, out var q);
            if (o.Flag("envelope", false) && Envelope(o, view, q) is { } env) DrawArea(s, env);
            var n = Math.Max(0, Math.Min(12, o.Int("ghosts", 0)));
            foreach (var v in GhostValues(o, q, n))
            {
                var mj = IndexOf(MotionJoint(o));
                var gq = (double[])q.Clone();
                gq[mj] = v;
                var gp = Pose(o, gq);
                if (!gp.Ok) continue;
                var g = new List<Primitive>();
                DrawSticks(s, gp, view, g, RS.Ghost);
                if (g.Count > 0) s.Add(new GroupPrim(g) { Tag = RoboTags.Ghost });
            }
            if (IsSchematic(o)) DrawSchematic(s, pose, view);
            else DrawBodies(s, pose, view);
            if (o.Flag("labels", false)) DrawLabels(s, pose, view, ctx.Lang);
            if (!pose.Ok)
                s.Add(Rb.FitText(new Vec2(0, s.H / 2 - s.TextSize), ctx.Lang == Lang.De ? "Pose nicht erreichbar" : "pose not reachable", s.TextSize, s.W / 2, s.H / 2, RoboTags.NoReach, italic: true));
            return s.Items;
        }

        /// <summary>Values of the moved joint for the ghost positions: evenly over its limits.</summary>
        public IEnumerable<double> GhostValues(SketchObject o, double[] q, int n)
        {
            if (n <= 0) yield break;
            var j = MotionJoint(o);
            var (lo, hi) = Limit(o, j);
            if (n == 1) { var cur = q[IndexOf(j)]; yield return Math.Abs(cur - lo) > Math.Abs(cur - hi) ? lo : hi; yield break; }
            for (var k = 0; k < n; k++) yield return lo + (hi - lo) * k / (n - 1);
        }

        protected static void DrawArea(ArmScene s, Area2 env)
        {
            if (env.Fill.Count >= 3) s.Add(Prim.Polygon(env.Fill.Select(s.L).ToList(), RS.Area(Fill.Solid(RoboColors.EnvelopeTint))), RoboTags.Envelope);
            var st = Style.ThinLine with { Stroke = RoboColors.Envelope, StrokeWidth = 0.25 };
            foreach (var (pts, closed) in env.Strokes)
                if (pts.Count >= 2) s.Add(Prim.Polyline(pts.Select(s.L).ToList(), st, closed), RoboTags.Envelope);
        }

        private static Style FillOf(BodyKind k) => k switch { BodyKind.Dark => RS.Dark, BodyKind.White => RS.White, _ => RS.Body };

        protected static void DrawBodies(ArmScene s, ArmPose pose, string view)
        {
            var vd = Proj.ViewDir(view);
            foreach (var b in pose.Bodies.OrderByDescending(b => b.Depth(view)))
            {
                var outline = b.Outline(view);
                if (outline.Count < 2) continue;
                s.Add(Prim.Polygon(outline.Select(s.L).ToList(), FillOf(b.Kind)), b.Tag);
                if (b.Marker is { } m && Math.Abs(m.Axis.Dot(vd)) > 0.85)
                {
                    var c = s.L(Proj.To2(m.C, view));
                    var r = Math.Max(0.15, m.R * s.S);
                    s.Add(Prim.Circle(c.X, c.Y, r, RS.White with { StrokeWidth = 0.25 }), RoboTags.Joint);
                    s.Add(Prim.Circle(c.X, c.Y, Math.Max(0.08, r * 0.3), RS.Black), RoboTags.Joint);
                }
            }
            if (pose.FlangeMark is { } mark && Math.Abs(pose.ToolDir.Dot(vd)) > 0.6)
            {
                var p = s.L(Proj.To2(mark, view));
                s.Add(Prim.Circle(p.X, p.Y, Math.Max(0.12, pose.FlangeRadius * s.S * 0.18), RS.Black), RoboTags.Flange);
            }
        }

        protected static void DrawSticks(ArmScene s, ArmPose pose, string view, List<Primitive> into, Style style)
        {
            foreach (var chain in pose.Sticks)
            {
                var pts = chain.Select(p => s.L(Proj.To2(p, view))).ToList();
                if (pts.Count >= 2) into.Add(Prim.Polyline(pts, style) with { Tag = RoboTags.Link });
            }
            foreach (var j in pose.Joints)
            {
                var c = s.L(Proj.To2(j.P, view));
                into.Add(Prim.Circle(c.X, c.Y, s.R * 0.7, style) with { Tag = RoboTags.Joint });
            }
        }

        protected static void DrawSchematic(ArmScene s, ArmPose pose, string view)
        {
            var vd = Proj.ViewDir(view);
            var r = s.R;
            // Ground symbol under the base.
            var bp = s.L(Proj.To2(pose.Base, view));
            if (!pose.Ground) { }
            else if (view == RoboViews.Top)
                s.Add(Prim.Circle(bp.X, bp.Y, 2.4 * r, RS.HatchWhite(Math.Max(0.5, 0.8 * r))), RoboTags.Base);
            else
            {
                s.Add(Prim.Line(bp + new Vec2(-3.2 * r, 0), bp + new Vec2(3.2 * r, 0), RS.Wide), RoboTags.Base);
                var n = 6;
                var dir = pose.BaseUp ? -1 : 1;
                for (var i = 1; i <= n; i++)
                {
                    var x = bp.X - 3.2 * r + 6.4 * r * i / n;
                    var lean = Math.Min(1.2 * r, x - (bp.X - 3.2 * r));
                    s.Add(Prim.Line(new Vec2(x, bp.Y), new Vec2(x - lean, bp.Y + dir * 1.2 * r), RS.Thin), RoboTags.Base);
                }
            }
            foreach (var (a, b) in pose.Guides)
                s.Add(Prim.Line(s.L(Proj.To2(a, view)), s.L(Proj.To2(b, view)), RS.Thin), RoboTags.Link);
            foreach (var chain in pose.Sticks)
            {
                var pts = chain.Select(p => s.L(Proj.To2(p, view))).ToList();
                if (pts.Count >= 2) s.Add(Prim.Polyline(pts, RS.Wide), RoboTags.Link);
            }
            // Flange: short plate across the tool axis.
            var f = s.L(Proj.To2(pose.Flange, view));
            var td = Proj.To2(pose.Flange + pose.ToolDir, view) - Proj.To2(pose.Flange, view);
            var across = td.Length > 0.3 ? td.Normalized().Perp : new Vec2(1, 0);
            if (td.Length > 0.3) s.Add(Prim.Line(f - across * (1.4 * r), f + across * (1.4 * r), RS.Wide), RoboTags.Flange);
            else s.Add(Prim.Circle(f.X, f.Y, 1.1 * r, RS.Medium), RoboTags.Flange);
            foreach (var j in pose.Joints)
            {
                var c = s.L(Proj.To2(j.P, view));
                var ap = Proj.To2(j.P + j.Axis, view) - Proj.To2(j.P, view);
                var facing = Math.Abs(j.Axis.Normalized().Dot(vd));
                switch (j.Kind)
                {
                    case JointKind.Spherical:
                        s.Add(Prim.Circle(c.X, c.Y, r, RS.White), RoboTags.Joint);
                        s.Add(Prim.Circle(c.X, c.Y, 0.35 * r, RS.Black), RoboTags.Joint);
                        break;
                    case JointKind.Prismatic:
                        s.Add(Block(c, ap.Length > 0.2 ? ap : new Vec2(1, 0), 1.5 * r, 0.9 * r, RS.White), RoboTags.Joint);
                        break;
                    default:
                        if (facing >= 0.6) s.Add(Prim.Circle(c.X, c.Y, r, RS.White), RoboTags.Joint);
                        else
                        {
                            // Axis in the drawing plane: a short cylinder seen from the side, across the axis line.
                            s.Add(Block(c, ap, 1.3 * r, 0.75 * r, RS.White), RoboTags.Joint);
                            var u = ap.Normalized();
                            s.Add(Prim.Line(c - u * (1.9 * r), c + u * (1.9 * r), RS.Center), RoboTags.Joint);
                        }
                        break;
                }
            }
        }

        private static PathPrim Block(Vec2 c, Vec2 axis, double halfLen, double halfH, Style style)
        {
            var u = axis.Normalized();
            if (u.Length < Geo.Eps) u = new Vec2(1, 0);
            var v = u.Perp;
            return Prim.Polygon(new[] { c - u * halfLen - v * halfH, c + u * halfLen - v * halfH, c + u * halfLen + v * halfH, c - u * halfLen + v * halfH }, style);
        }

        protected void DrawLabels(ArmScene s, ArmPose pose, string view, Lang lang)
        {
            // Joints that coincide in the projection share one label ("J1/J2").
            var labels = new List<(Vec2 At, string Text)>();
            foreach (var j in pose.Joints)
            {
                var def = Joints.FirstOrDefault(d => d.Key == j.Key);
                if (def is null) continue;
                var c = s.L(Proj.To2(j.P, view));
                var i = labels.FindIndex(l => l.At.DistanceTo(c) < 1.4 * s.TextSize);
                if (i >= 0) labels[i] = (labels[i].At, labels[i].Text + "/" + def.Short.Get(lang));
                else labels.Add((c, def.Short.Get(lang)));
            }
            foreach (var (c, text) in labels)
            {
                var at = c + new Vec2(1.6 * s.R + 0.3 * s.TextSize * text.Length * 0.55 + 0.3 * s.TextSize, -1.6 * s.R - 0.3 * s.TextSize);
                s.Add(Rb.FitText(at, text, s.TextSize * 0.85, s.W / 2, s.H / 2, RoboTags.Label, bold: true));
            }
        }

        public override IEnumerable<Anchor> Anchors(SketchObject o, RenderContext ctx)
        {
            var view = ViewOf(o);
            var s = SceneFor(o, out var pose, out _);
            var f = s.L(Proj.To2(pose.Flange, view));
            var b = s.L(Proj.To2(pose.Base, view));
            yield return Anchor.Point(AnchorRole.Mount, b, "base");
            // The flange faces along the tool axis where that axis shows in the view (tools docked with "+" turn with it).
            var td = s.L(Proj.To2(pose.Flange + pose.ToolDir, view)) - f;
            yield return td.Length > 0.3 * s.S ? Anchor.Directed(AnchorRole.Mount, f, td, "flange", pose.FlangeRadius * s.S) : Anchor.Point(AnchorRole.Mount, f, "flange");
            yield return Anchor.Point(AnchorRole.Port, f, "tcp");
            // Floor-standing robots: the base also faces down to a carrier (AGV deck, carriage of a linear axis; their
            // directed mount without an id), so the robot follows when the carrier moves (Coupling). No id: no "+" here.
            if (pose.Ground && !pose.BaseUp) yield return Anchor.Directed(AnchorRole.Mount, b, new Vec2(0, 1));
        }

        /// <summary>Frames of the moved joint: from the current value to one limit, to the other and back (first = current).</summary>
        public override IReadOnlyList<SketchObject> AnimationFrames(SketchObject o, int count)
        {
            if (count < 2) return Array.Empty<SketchObject>();
            var j = MotionJoint(o);
            var (lo, hi) = Limit(o, j);
            if (hi < lo) (lo, hi) = (hi, lo);
            var cur = Geo.Clamp(o.Num(j.Key, j.Default), lo, hi);
            var total = (hi - cur) + (hi - lo) + (cur - lo);
            if (total < 1e-9) return Array.Empty<SketchObject>();
            var frames = new List<SketchObject> { o };
            for (var k = 1; k < count; k++)
            {
                var d = total * k / count;
                double v;
                if (d <= hi - cur) v = cur + d;
                else if (d <= (hi - cur) + (hi - lo)) v = hi - (d - (hi - cur));
                else v = lo + (d - (hi - cur) - (hi - lo));
                frames.Add(o.WithParam(j.Key, Math.Round(v, 6)));
            }
            return frames;
        }

        /// <summary>Keeps the drawing scale when the view changes: the size follows the frame of the target view.</summary>
        public override Size2 SizeForView(SketchObject o, string toView, RenderContext ctx)
        {
            var s = SceneFor(o, out _, out _);
            var model = ModelRect(o, toView);
            var k = s.S / (1 - 2 * ArmScene.Margin);
            return new Size2(Math.Max(1, model.W * k), Math.Max(1, model.H * k));
        }

        /// <summary>
        /// Geometry and limit changes keep the drawing scale and the base position on the page (the box follows the robot).
        /// </summary>
        public override SketchObject OnParamChanged(SketchObject before, SketchObject after, string key)
            => key is "style" or "labels" or "ghosts" ? after : KeepScale(before, after);

        /// <summary>
        /// <paramref name="after"/> with the drawing scale and the base position of <paramref name="before"/>: the box
        /// follows the new framing (joint, geometry, limit, moved-joint and envelope changes), the robot does not jump.
        /// </summary>
        public SketchObject KeepScale(SketchObject before, SketchObject after)
        {
            var p0 = Pose(before, Q(before));
            var model0 = ModelRect(before, ViewOf(before));
            var s0 = new ArmScene(before.Size, model0);
            var view = ViewOf(after);
            var p1 = Pose(after, Q(after));
            var model = ModelRect(after, view);
            var tol = 1e-9 * Math.Max(1, Math.Max(model0.W, model0.H));
            if (view == ViewOf(before) && Math.Abs(model.X - model0.X) < tol && Math.Abs(model.Y - model0.Y) < tol
                && Math.Abs(model.W - model0.W) < tol && Math.Abs(model.H - model0.H) < tol) return after;
            var k = s0.S / (1 - 2 * ArmScene.Margin);
            var sized = after with { Size = new Size2(Math.Max(1, model.W * k), Math.Max(1, model.H * k)) };
            var s1 = new ArmScene(sized.Size, model);
            var b0 = s0.L(Proj.To2(p0.Base, ViewOf(before)));
            var b1 = s1.L(Proj.To2(p1.Base, view));
            var shift = before.Matrix().ApplyLinear(b0 - b1);
            return sized with { Transform = sized.Transform with { X = sized.Transform.X + shift.X, Y = sized.Transform.Y + shift.Y } };
        }

        // ------------------------------------------------------------------ joint grips

        /// <summary>Snap of dragged joint values: 1° for revolute joints, 5 mm for linear axes.</summary>
        public const double AngleSnap = 1, StrokeSnap = 5;

        /// <summary>
        /// A joint grip in local coordinates: the joint <see cref="Def"/>, its projected centre, the lever point the grip sits
        /// on (index into <see cref="LeverPoints"/>), the probe step and, for linear axes, the local displacement per mm.
        /// </summary>
        private sealed record JointGrip(JointDef Def, int Index, Vec2 Centre, Vec2 At, int Lever, double Probe, Vec2 PerUnit, double RatePerDeg);

        /// <summary>Points a joint grip can sit on, in chain order: the schematic joints, then the flange.</summary>
        private static List<V3> LeverPoints(ArmPose p) => p.Joints.Select(j => j.P).Append(p.Flange).ToList();

        /// <summary>
        /// Grips of the joints whose motion shows in the view: revolute joints whose axis faces the viewer (the first point
        /// further down the chain that turns about the joint carries the grip) and linear axes that move across the view (the
        /// first point that moves with the axis). Joints whose grip would sit on another grip are left out.
        /// </summary>
        private List<JointGrip> JointGrips(SketchObject o, ArmScene s, ArmPose pose, double[] q)
        {
            var view = ViewOf(o);
            var vd = Proj.ViewDir(view);
            var list = new List<JointGrip>();
            if (!pose.Ok) return list;
            var pts0 = LeverPoints(pose);
            Vec2 L(V3 p) => s.L(Proj.To2(p, view));
            for (var i = 0; i < Joints.Count; i++)
            {
                var def = Joints[i];
                var k = pose.Joints.FindIndex(x => x.Key == def.Key);
                if (k < 0) continue;
                var sym = pose.Joints[k];
                var prismatic = sym.Kind == JointKind.Prismatic;
                if (!prismatic && (sym.Kind != JointKind.Revolute || Math.Abs(sym.Axis.Normalized().Dot(vd)) < 0.6)) continue;
                var (lo, hi) = Limit(o, def);
                var probe = prismatic ? Math.Max(1, Math.Abs(hi - lo) * 0.01) : 5.0;
                var qq = (double[])q.Clone();
                // Probe towards the inside of the range so the probed pose stays within the limits.
                if (q[i] + probe > Math.Max(lo, hi)) probe = -probe;
                qq[i] = q[i] + probe;
                var p1 = Pose(o, qq);
                if (!p1.Ok) continue;
                var pts1 = LeverPoints(p1);
                if (pts1.Count != pts0.Count) continue;
                var c = L(sym.P);
                for (var m = prismatic ? k : k + 1; m < pts0.Count; m++)
                {
                    Vec2 a = L(pts0[m]), b = L(pts1[m]);
                    var moved = (b - a).Length;
                    if (prismatic)
                    {
                        if (moved < 0.3 * Math.Abs(probe) * s.S) continue;
                        list.Add(new JointGrip(def, i, c, a, m, probe, (b - a) / probe, 0));
                        break;
                    }
                    var dist = (a - c).Length;
                    if (dist < 3 * s.R || moved < 0.5 * dist * Geo.DegToRad(Math.Abs(probe))) continue;
                    var rate = Wrap(Math.Atan2(b.Y - c.Y, b.X - c.X) - Math.Atan2(a.Y - c.Y, a.X - c.X)) / probe;
                    if (Math.Abs(rate) < 1e-6) break;
                    list.Add(new JointGrip(def, i, c, a, m, probe, Vec2.Zero, rate));
                    break;
                }
            }
            // Coinciding grips (a wrist seen end-on): the first joint keeps its grip.
            var kept = new List<JointGrip>();
            foreach (var g in list)
                if (kept.All(x => x.At.DistanceTo(g.At) >= 2 * s.R)) kept.Add(g);
            return kept;
        }

        private static double Wrap(double rad)
        {
            while (rad > Math.PI) rad -= 2 * Math.PI;
            while (rad <= -Math.PI) rad += 2 * Math.PI;
            return rad;
        }

        private static string Key(JointDef j) => "joint." + j.Key;

        private static I18nText GripLabel(JointDef j, double v)
        {
            var value = (v < 0 ? "−" : "") + Rb.Fmt(Math.Abs(v)) + (j.Prismatic ? " mm" : "°");
            var de = j.Short.De ?? j.Short.En;
            return j.Prismatic
                ? new I18nText($"Axis position {j.Short.En}: {value}", $"Achsstellung {de}: {value}")
                : new I18nText($"Joint angle {j.Short.En}: {value}", $"Gelenkwinkel {de}: {value}");
        }

        /// <summary>
        /// Joint grips ("joint.j2", "joint.x" …): revolute joints are dragged about their axis (free motion, the type keeps
        /// the grip on its arc), linear axes along their projected direction.
        /// </summary>
        public override IEnumerable<DragHandle> DragHandles(SketchObject o, RenderContext ctx)
        {
            var s = SceneFor(o, out var pose, out var q);
            var m = o.Matrix();
            foreach (var g in JointGrips(o, s, pose, q))
            {
                var local = new DragHandle(Key(g.Def), g.At, DragConstraint.Free, GripLabel(g.Def, q[g.Index]));
                if (!g.Def.Prismatic) { yield return Dragging.ToPage(local, o); continue; }
                var d = g.PerUnit;
                var h = local with { Constraint = Math.Abs(d.X) >= Math.Abs(d.Y) ? DragConstraint.Horizontal : DragConstraint.Vertical };
                yield return Dragging.ToPage(h, o) with { Direction = m.ApplyLinear(d).Normalized() };
            }
        }

        /// <summary>
        /// The joint of grip <paramref name="key"/> set so that its lever point follows the pointer: revolute joints turn by
        /// the pointer's angle about the joint (refined on the projected pose, snapped to 1°, wrapped into and clamped to the
        /// joint limits), linear axes move by the pointer's travel along the axis (snapped to 5 mm). The base stays in place
        /// and the drawing scale is kept (<see cref="KeepScale"/>).
        /// </summary>
        public override SketchObject MoveHandle(SketchObject o, string key, Vec2 pagePos, RenderContext ctx)
        {
            var s = SceneFor(o, out var pose, out var q);
            var g = JointGrips(o, s, pose, q).FirstOrDefault(x => Key(x.Def) == key);
            if (g is null) return o;
            var p = o.Matrix().Invert().Apply(pagePos);
            var (lo, hi) = Limit(o, g.Def);
            if (hi < lo) (lo, hi) = (hi, lo);
            double v;
            if (g.Def.Prismatic)
            {
                var d2 = g.PerUnit.Dot(g.PerUnit);
                if (d2 < 1e-12) return o;
                v = Dragging.Snap(q[g.Index] + (p - g.At).Dot(g.PerUnit) / d2, StrokeSnap);
            }
            else
            {
                if ((p - g.Centre).Length < 1e-9) return o;
                var target = Math.Atan2(p.Y - g.Centre.Y, p.X - g.Centre.X);
                var view = ViewOf(o);
                double AngleAt(double value)
                {
                    var qq = (double[])q.Clone();
                    qq[g.Index] = value;
                    var pp = Pose(o, qq);
                    var pts = LeverPoints(pp);
                    if (!pp.Ok || pts.Count <= g.Lever) return double.NaN;
                    var a = s.L(Proj.To2(pts[g.Lever], view));
                    return Math.Atan2(a.Y - g.Centre.Y, a.X - g.Centre.X);
                }
                v = q[g.Index] + Wrap(target - Math.Atan2(g.At.Y - g.Centre.Y, g.At.X - g.Centre.X)) / g.RatePerDeg;
                // A joint axis that is tilted to the view projects the lever's circle as an ellipse: two corrections.
                for (var it = 0; it < 2; it++)
                {
                    var now = AngleAt(v);
                    if (double.IsNaN(now)) break;
                    v += Wrap(target - now) / g.RatePerDeg;
                }
                // Into the joint's range: the turn the other way round when that lies within the limits.
                foreach (var alt in new[] { v - 360, v + 360 })
                    if ((v < lo || v > hi) && alt >= lo && alt <= hi) v = alt;
                v = Dragging.Snap(v, AngleSnap);
            }
            v = Geo.Clamp(v, lo, hi);
            return KeepScale(o, o.WithParam(g.Def.Key, v));
        }

        public override IEnumerable<ContextAction> Actions(SketchObject o, Lang lang)
        {
            var j = MotionJoint(o);
            var (lo, hi) = Limit(o, j);
            var step = j.Step;
            var unit = j.Prismatic ? " mm" : "°";
            string En(string sign) => $"{j.Short.En} {sign}{Rb.Fmt(step)}{unit}";
            string De(string sign) => $"{j.Short.De ?? j.Short.En} {sign}{Rb.Fmt(step)}{unit}";
            yield return new ContextAction("robot.joint.next", new I18nText(En("+"), De("+")), IconIds.AngleNext,
                x => x.WithParam(j.Key, Geo.Clamp(x.Num(j.Key, j.Default) + step, Math.Min(lo, hi), Math.Max(lo, hi)))) { Group = "joint", ParamKeys = new[] { j.Key } };
            yield return new ContextAction("robot.joint.prev", new I18nText(En("−"), De("−")), IconIds.AnglePrev,
                x => x.WithParam(j.Key, Geo.Clamp(x.Num(j.Key, j.Default) - step, Math.Min(lo, hi), Math.Max(lo, hi)))) { Group = "joint", ParamKeys = new[] { j.Key } };
            // The joint that "+"/"−" move is a choice among the joints (not a "next joint" button).
            var jointChoice = new ActionChoice("robot.motion", new I18nText("Joint", "Achse"));
            foreach (var d in Joints)
            {
                var key = d.Key;
                yield return ActionChoices.Option(jointChoice, key, new I18nText(d.Short.En, d.Short.De ?? d.Short.En), "", key == j.Key, x => KeepScale(x, x.WithParam("motion", key))) with { Group = "joint", ParamKeys = new[] { "motion" } };
            }
            yield return new ContextAction("robot.home", new I18nText("Home position", "Grundstellung"), IconIds.Home, x =>
            {
                var r = x;
                foreach (var d in Joints) r = r.WithParam(d.Key, d.Default);
                return KeepScale(x, r);
            }) { Group = "joint" };
            var ghosts = o.Int("ghosts", 0);
            yield return new ContextAction("robot.ghosts", new I18nText("Ghost positions", "Zwischenlagen"), IconIds.Ghosts,
                x => x.WithParam("ghosts", x.Int("ghosts", 0) > 0 ? 0 : 4)) { IsActive = ghosts > 0, Group = "motion", ParamKeys = new[] { "ghosts" } };
            yield return new ContextAction("robot.envelope", new I18nText("Reach envelope", "Arbeitsraum"), IconIds.Toggle,
                x => KeepScale(x, x.WithParam("envelope", !x.Flag("envelope", false)))) { IsActive = o.Flag("envelope", false), Group = "motion", ParamKeys = new[] { "envelope" } };
            foreach (var opt in Rb.Choice(o, "robot.style", StyleParam, "style")) yield return opt;
            yield return Rb.Toggle(o, "robot.labels", new I18nText("Joint labels", "Achsbeschriftung"), IconIds.LabelShow, "labels", false, "annotation");
        }

        public override Primitive ApplyOverride(Primitive p, Style over) => Rb.Override(p, over);

        /// <summary>Length parameter of the object, clamped to a sane range.</summary>
        protected static double Len(SketchObject o, string key, double def, double min = 1) => Geo.Clamp(o.Num(key, def), min, 1e5);

        protected static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
