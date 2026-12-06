using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CarltonDesktopPet
{
    public class RenderSnapshot
    {
        public PetAppearance Appearance;
        public PetBehaviorState State;
        public double Time;
        public double Yaw;            // 0 = front, +PI/2 = facing right, PI = back, -PI/2 = facing left
        public double SpinVelocity;   // rad/s
        public int SpinCombo;         // 0..5
        public double ScaleX = 1.0;
        public double ScaleY = 1.0;
        public double TiltDeg;
        public double JumpOffset;     // >= 0 hover/bounce height above shadow
        public double ShadowScale = 1.0;
        public double WalkPhase;
        public double BlinkAmount;    // 0 = open, 1 = closed
        public double LookX;          // -1..1 subtle gaze toward mouse
        public double LookY;          // -1..1
        public double BlushIntensity;
        public double RecallGlow;     // 0..1 translucent cyan silhouette flash during recall/spawn
        public double VelocityX;      // used to trail cloth hem dynamically
        public string BubbleText;
        public double BubbleAlpha;
        public List<PetParticle> Particles;
        public bool UseCustomSkin;
    }

    public class CustomSkinFrames
    {
        public List<BitmapSource> IdleFrames = new List<BitmapSource>();
        public List<BitmapSource> SpinFrames = new List<BitmapSource>();
        public bool HasAny { get { return IdleFrames.Count > 0 || SpinFrames.Count > 0; } }

        public static CustomSkinFrames LoadFromFolder(string folder)
        {
            var result = new CustomSkinFrames();
            if (!Directory.Exists(folder)) return result;

            LoadImageFrames(folder, new[] { "idle.gif", "idle.png", "carlton.gif", "carlton.png" }, result.IdleFrames);
            LoadImageFrames(folder, new[] { "spin.gif", "spin.png" }, result.SpinFrames);
            return result;
        }

        private static void LoadImageFrames(string folder, string[] candidates, List<BitmapSource> target)
        {
            foreach (string name in candidates)
            {
                string path = Path.Combine(folder, name);
                if (!File.Exists(path)) continue;
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        foreach (var frame in decoder.Frames)
                        {
                            frame.Freeze();
                            target.Add(frame);
                        }
                    }
                    if (target.Count > 0) return;
                }
                catch
                {
                    // Skip broken image file
                }
            }
        }
    }

    /// <summary>
    /// Authentic Arknights Carlton renderer: stitched snow-white ghost-sheet puppy with
    /// upright pointy ears, dark charcoal stubby legs, 360-degree vertical-axis turntable spin,
    /// expressive faces (dot-eyes, >_< vortex spin, teary pout, side snout), and Morpheus cyan/star VFX.
    /// </summary>
    public class CarltonCanvas : FrameworkElement
    {
        public const double BaseSize = 220.0;
        private RenderSnapshot _snap;
        private CustomSkinFrames _customSkin;

        public CarltonCanvas()
        {
            Width = BaseSize;
            Height = BaseSize;
            IsHitTestVisible = true;
        }

        public void SetCustomSkin(CustomSkinFrames skin)
        {
            _customSkin = skin;
        }

        public void UpdateSnapshot(RenderSnapshot snap)
        {
            _snap = snap;
            InvalidateVisual();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            double dx = (p.X - 110.0) / 56.0;
            double dy = (p.Y - 134.0) / 58.0;
            if (dx * dx + dy * dy <= 1.0)
            {
                return new PointHitTestResult(this, p);
            }
            return null;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_snap == null || _snap.Appearance == null) return;

            var s = _snap;
            var a = s.Appearance;
            const double cx = 110.0;
            const double groundY = 186.0;

            // 1. Soft dark elliptical ground shadow (matches game tile shadow)
            DrawGroundShadow(dc, cx, groundY + 3.0, s.ShadowScale);

            // 2. Back particles (concentric Morpheus ripple rings & landing dust)
            DrawParticles(dc, s.Particles, true);

            // 3. Optional custom sprite/GIF mode
            if (s.UseCustomSkin && _customSkin != null && _customSkin.HasAny)
            {
                DrawCustomSkin(dc, s, cx, groundY);
                DrawParticles(dc, s.Particles, false);
                DrawSpeechBubble(dc, s, cx, groundY - 118.0 - s.JumpOffset);
                return;
            }

            // 4. Concentric white/cyan ripple rings under Carlton when spinning/recalled
            double absSpin = Math.Abs(s.SpinVelocity);
            if (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.RecallDash ||
                (s.State == PetBehaviorState.OrbitDance && s.SpinCombo >= 2) || absSpin > 8.0)
            {
                DrawMorpheusFloorRipples(dc, cx, groundY + 1.0, s.Time, absSpin, s.SpinCombo, a);
            }

            // 5. Transform stack anchored at foot baseline
            dc.PushTransform(new TranslateTransform(0.0, -s.JumpOffset));
            dc.PushTransform(new RotateTransform(s.TiltDeg, cx, groundY - 42.0));
            dc.PushTransform(new ScaleTransform(s.ScaleX, s.ScaleY, cx, groundY));

            bool pushedRecallOpacity = false;
            if (s.RecallGlow > 0.08)
            {
                dc.PushOpacity(1.0 - s.RecallGlow * 0.35);
                pushedRecallOpacity = true;
            }

            DrawGhostSheetCarlton(dc, s, a, cx, groundY, absSpin);

            if (pushedRecallOpacity)
            {
                dc.Pop();
            }

            // 6. High-speed cyan-white vortex smear & crescent arcs during fast spin/dash
            bool showStreaks = (s.State == PetBehaviorState.RecallDash) ||
                               (s.State == PetBehaviorState.OrbitDance && s.SpinCombo >= 2) ||
                               (s.State != PetBehaviorState.OrbitDance && absSpin > 5.5);
            if (showStreaks)
            {
                DrawSpinVortexStreaks(dc, cx, groundY - 46.0, s.Time, absSpin, s.SpinCombo, a);
            }

            // 7. Dizzy hollow 4-point stars circling above pointy ears
            if (s.State == PetBehaviorState.Dizzy)
            {
                DrawDizzyStars(dc, cx, groundY - 112.0, s.Time, a.SparkleGold, a.OutlineColor);
            }

            dc.Pop(); // Scale
            dc.Pop(); // Rotate
            dc.Pop(); // Translate

            // 8. Foreground particles (hollow 4-point stars, '+' sparkles, tears, hearts, Zzz)
            DrawParticles(dc, s.Particles, false);

            // 9. Compact speech bubble
            if (!string.IsNullOrEmpty(s.BubbleText) && s.BubbleAlpha > 0.02)
            {
                DrawSpeechBubble(dc, s, cx, groundY - 126.0 - s.JumpOffset);
            }
        }

        private void DrawGhostSheetCarlton(DrawingContext dc, RenderSnapshot s, PetAppearance a, double cx, double groundY, double absSpin)
        {
            double c = Math.Cos(s.Yaw);      // +1 = front, 0 = profile, -1 = back
            double sinY = Math.Sin(s.Yaw);   // +1 = facing right, -1 = facing left
            double spinFactor = Math.Min(1.0, absSpin / 16.0);
            double breath = Math.Sin(s.Time * (s.State == PetBehaviorState.Sleep ? 2.1 : 3.4));
            double clothFlutter = Math.Sin(s.Time * (4.8 + spinFactor * 12.0));
            double dragLag = Math.Max(-13.0, Math.Min(13.0, -s.VelocityX * 0.026));

            Pen outline = MakePen(a.OutlineColor, 2.35);
            Pen thinOutline = MakePen(a.OutlineColor, 1.85);
            Pen stitchPen = MakePen(Color.FromArgb(145, a.StitchColor.R, a.StitchColor.G, a.StitchColor.B), 1.35);

            // Plump round dome crown coordinates (matches close-up game screenshot!)
            double crownY = groundY - 82.0 - breath * 1.1;
            double hemY = groundY - 14.0;
            if (s.State == PetBehaviorState.Sleep)
            {
                crownY += 6.0;
                hemY = groundY - 6.0;
            }

            // --- A. Dark charcoal underbody & chubby rounded stubby feet peeking beneath sheet ---
            DrawUnderbodyAndLegs(dc, cx, groundY, hemY, c, sinY, s, a, spinFactor, dragLag);

            // --- B. Two soft curved leaf/puppy ears sitting cleanly BEHIND the plump round dome ---
            // Drawing both ears behind the round dome silhouette lets the smooth semicircular head
            // arch read clearly and gives Carlton that unmistakable plump, chubby cuteness!
            double earSpan = 20.5 * Math.Abs(c) + 5.5 * Math.Abs(sinY);
            double leftEarX = cx - earSpan;
            double rightEarX = cx + earSpan;
            bool leftEarBehind = sinY > 0.12;
            bool sleepy = (s.State == PetBehaviorState.Sleep);
            int seamDir = a.MirrorSeam ? -1 : 1;

            if (leftEarBehind)
            {
                DrawCurvedEar(dc, leftEarX, crownY + 12.0, -1, c > -0.15 && seamDir > 0, a, outline, stitchPen, sleepy, true);
                DrawCurvedEar(dc, rightEarX, crownY + 12.0, 1, c > -0.15 && seamDir < 0, a, outline, stitchPen, sleepy, false);
            }
            else
            {
                DrawCurvedEar(dc, rightEarX, crownY + 12.0, 1, c > -0.15 && seamDir < 0, a, outline, stitchPen, sleepy, true);
                DrawCurvedEar(dc, leftEarX, crownY + 12.0, -1, c > -0.15 && seamDir > 0, a, outline, stitchPen, sleepy, false);
            }

            // --- C. Unified plump round-dome bell-shaped ghost sheet (smooth curves, zero sharp corners!) ---
            double halfSkirt = 44.0 + spinFactor * 10.5 + (s.State == PetBehaviorState.Sleep ? 4.5 : 0.0);
            double headR = 32.5 + spinFactor * 1.5;
            double snoutBulge = (Math.Abs(sinY) > 0.42 && c > -0.30)
                ? (Math.Sign(sinY) * Math.Pow((Math.Abs(sinY) - 0.35) / 0.65, 1.15) * 8.0)
                : 0.0;

            double waveAmp = 2.4 + spinFactor * 3.4 + (s.State == PetBehaviorState.Dragged ? 2.8 : 0.0);
            double w1 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0)) * waveAmp;
            double w2 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0) + 2.1) * waveAmp;
            double w3 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0) + 4.2) * waveAmp;

            // Soft spherical volumetric highlight on the plump forehead
            Color hiCol = s.RecallGlow > 0.05 ? BlendColor(a.SheetHighlight, a.TrailCyan, s.RecallGlow * 0.45) : a.SheetHighlight;
            Color midCol = s.RecallGlow > 0.05 ? BlendColor(a.SheetMid, a.TrailCyan, s.RecallGlow * 0.35) : a.SheetMid;
            Color shCol = a.SheetShadow;

            var sheetGrad = new RadialGradientBrush();
            sheetGrad.GradientOrigin = new Point(0.42, 0.26);
            sheetGrad.Center = new Point(0.46, 0.36);
            sheetGrad.RadiusX = 0.72;
            sheetGrad.RadiusY = 0.76;
            sheetGrad.GradientStops.Add(new GradientStop(hiCol, 0.0));
            sheetGrad.GradientStops.Add(new GradientStop(midCol, 0.62));
            sheetGrad.GradientStops.Add(new GradientStop(shCol, 1.0));

            double domeBaseY = crownY + 26.0;
            double leftSnout = snoutBulge < 0 ? snoutBulge : 0.0;
            double rightSnout = snoutBulge > 0 ? snoutBulge : 0.0;

            Point leftCheek = new Point(cx - headR + leftSnout * 0.5, domeBaseY);
            Point rightCheek = new Point(cx + headR + rightSnout * 0.5, domeBaseY);
            Point leftCorner = new Point(cx - halfSkirt + dragLag, hemY - 6.0 + w1 * 0.45);
            Point rightCorner = new Point(cx + halfSkirt + dragLag, hemY - 6.0 + w2 * 0.45);
            Point botLeft = new Point(cx - halfSkirt * 0.64 + dragLag * 0.75, hemY + 4.5 + w2 * 0.35);
            Point botMid = new Point(cx + dragLag * 0.45, hemY + 5.8 - w1 * 0.30);
            Point botRight = new Point(cx + halfSkirt * 0.64 + dragLag * 0.75, hemY + 4.5 + w3 * 0.35);

            var sheetGeo = new StreamGeometry();
            using (var ctx = sheetGeo.Open())
            {
                // Start at top center of the big plump round dome
                ctx.BeginFigure(new Point(cx, crownY), true, true);

                // Right upper dome arc (juicy smooth semicircle!)
                ctx.BezierTo(
                    new Point(cx + headR * 0.66, crownY),
                    new Point(cx + headR + rightSnout * 0.4, crownY + 10.0),
                    rightCheek, true, true);

                // Right cloak slope flowing softly down to a rounded pillowy corner
                ctx.BezierTo(
                    new Point(cx + headR + 4.5 + rightSnout, domeBaseY + 15.0),
                    new Point(cx + halfSkirt + 3.5 + dragLag * 0.7, hemY - 22.0),
                    rightCorner, true, true);

                // Rounded soft right bottom turn (NO sharp spike!)
                ctx.QuadraticBezierTo(
                    new Point(cx + halfSkirt + 1.0 + dragLag * 0.9, hemY + 3.5 + w3 * 0.3),
                    botRight, true, true);

                // Gentle pillowy rounded bottom scallops curving warmly underneath
                ctx.QuadraticBezierTo(
                    new Point(cx + halfSkirt * 0.32 + dragLag * 0.6, hemY + 8.5 + w2 * 0.35),
                    botMid, true, true);
                ctx.QuadraticBezierTo(
                    new Point(cx - halfSkirt * 0.32 + dragLag * 0.6, hemY + 8.5 + w1 * 0.35),
                    botLeft, true, true);

                // Rounded soft left bottom turn (NO sharp spike!)
                ctx.QuadraticBezierTo(
                    new Point(cx - halfSkirt - 1.0 + dragLag * 0.9, hemY + 3.5 + w1 * 0.3),
                    leftCorner, true, true);

                // Left cloak slope rising softly back into the plump round cheek
                ctx.BezierTo(
                    new Point(cx - halfSkirt - 3.5 + dragLag * 0.7, hemY - 22.0),
                    new Point(cx - headR - 4.5 + leftSnout, domeBaseY + 15.0),
                    leftCheek, true, true);

                // Left upper dome arc closing smoothly at crown center
                ctx.BezierTo(
                    new Point(cx - headR + leftSnout * 0.4, crownY + 10.0),
                    new Point(cx - headR * 0.66, crownY),
                    new Point(cx, crownY), true, true);
            }
            sheetGeo.Freeze();
            dc.DrawGeometry(sheetGrad, outline, sheetGeo);

            // --- D. Delicate soft cloth fold shading & gentle diagonal cloak drape (matches close-up!) ---
            DrawSoftClothDrapes(dc, cx, crownY, hemY, halfSkirt, dragLag, c, sinY, a, clothFlutter, seamDir);

            // --- E. Expressive round face (high & centered in the plump dome!) ---
            if (c > -0.12)
            {
                double faceShiftX = sinY * 22.0;
                double faceScaleX = 0.38 + 0.62 * Math.Max(0.0, c);
                double faceAlpha = c >= 0.08 ? 1.0 : Math.Max(0.0, (c + 0.12) / 0.20);
                DrawFace(dc, cx + faceShiftX, crownY + 25.5, faceScaleX, faceAlpha, sinY, c, s, a, thinOutline);
            }
        }

        private void DrawUnderbodyAndLegs(DrawingContext dc, double cx, double groundY, double hemY, double c, double sinY, RenderSnapshot s, PetAppearance a, double spinFactor, double dragLag)
        {
            var darkBrush = new SolidColorBrush(a.UnderbodyColor);
            var darkHi = new SolidColorBrush(a.UnderbodyHighlight);
            Pen darkOutline = MakePen(a.OutlineColor, 2.0);

            // Dark interior hollow under the ghost sheet hem
            double underW = 30.0 + spinFactor * 4.0;
            dc.DrawEllipse(darkBrush, null, new Point(cx + dragLag * 0.4, hemY - 1.0), underW, 10.5);

            if (s.State == PetBehaviorState.Sleep)
            {
                // Tucked cozy under sheet while sleeping, tiny paw tips barely showing
                dc.DrawEllipse(darkBrush, darkOutline, new Point(cx - 14.0, groundY - 3.5), 6.5, 3.8);
                dc.DrawEllipse(darkBrush, darkOutline, new Point(cx + 14.0, groundY - 3.5), 6.5, 3.8);
                return;
            }

            // Two pointed stubby dark charcoal feet rotating cleanly in 3D around Y-axis!
            double legHalfSep = 15.5 * Math.Abs(c) + 7.0 * Math.Abs(sinY);
            double lKick = 0.0;
            double rKick = 0.0;
            double lSwing = 0.0;
            double rSwing = 0.0;

            if (s.State == PetBehaviorState.Walk)
            {
                lKick = Math.Max(0.0, Math.Sin(s.WalkPhase * 2.2)) * 6.5;
                rKick = Math.Max(0.0, -Math.Sin(s.WalkPhase * 2.2)) * 6.5;
            }
            else if (s.State == PetBehaviorState.Dragged)
            {
                // Adorable helpless kicking legs when lifted (like Image 2!)
                lKick = Math.Sin(s.Time * 20.0) * 5.0 - 2.0;
                rKick = -Math.Sin(s.Time * 20.0) * 5.0 - 2.0;
                lSwing = Math.Sin(s.Time * 20.0) * 18.0;
                rSwing = -Math.Sin(s.Time * 20.0) * 18.0;
            }
            else if (spinFactor > 0.25)
            {
                // Slightly lifted/dangling while hovering and spinning
                lKick = 2.0 + Math.Sin(s.Time * 16.0) * 2.0;
                rKick = 2.0 - Math.Sin(s.Time * 16.0) * 2.0;
            }

            DrawPointedFoot(dc, cx - legHalfSep + dragLag * 0.5, hemY + 2.0 - lKick, -1, lSwing, darkBrush, darkHi, darkOutline);
            DrawPointedFoot(dc, cx + legHalfSep + dragLag * 0.5, hemY + 2.0 - rKick, 1, rSwing, darkBrush, darkHi, darkOutline);
        }

        private void DrawPointedFoot(DrawingContext dc, double x, double topY, int side, double angleDeg, Brush fill, Brush highlight, Pen outline)
        {
            dc.PushTransform(new RotateTransform(angleDeg, x, topY));
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                // Soft plump rounded dark paw (matches close-up screenshot!)
                ctx.BeginFigure(new Point(x - 8.5, topY - 1.0), true, true);
                ctx.QuadraticBezierTo(new Point(x - 6.0, topY + 10.5), new Point(x + side * 1.5, topY + 12.2), true, true);
                ctx.QuadraticBezierTo(new Point(x + 7.5, topY + 10.5), new Point(x + 8.5, topY - 1.0), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(fill, outline, g);
            dc.DrawEllipse(highlight, null, new Point(x - 1.5, topY + 3.5), 2.8, 3.0);
            dc.Pop();
        }

        private void DrawCurvedEar(DrawingContext dc, double earX, double baseY, int side, bool hasStitch, PetAppearance a, Pen outline, Pen stitchPen, bool sleepy, bool isBack)
        {
            double earH = sleepy ? 22.0 : 28.0;
            double tiltOut = side * (sleepy ? 5.5 : 3.2);
            var earGrad = new LinearGradientBrush(isBack ? a.SheetMid : a.SheetHighlight, a.SheetShadow, 95.0);

            // Soft convex leaf-shaped puppy/cat ear with gently rounded tip (matches close-up!)
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                Point baseOuter = new Point(earX + side * 10.5, baseY + 11.0);
                Point baseInner = new Point(earX - side * 9.5, baseY + 5.0);
                Point tip = new Point(earX + tiltOut, baseY - earH);

                ctx.BeginFigure(baseInner, true, true);
                ctx.QuadraticBezierTo(new Point(earX - side * 7.5, baseY - earH * 0.56), new Point(tip.X - side * 2.2, tip.Y + 1.5), true, true);
                ctx.QuadraticBezierTo(new Point(tip.X, tip.Y - 1.2), new Point(tip.X + side * 2.4, tip.Y + 2.0), true, true);
                ctx.QuadraticBezierTo(new Point(earX + side * 11.5, baseY - earH * 0.42), baseOuter, true, true);
                ctx.LineTo(baseInner, true, true);
            }
            g.Freeze();
            dc.DrawGeometry(earGrad, outline, g);

            // Delicate faint stitch across ear base (just like the left ear in the close-up!)
            if (hasStitch)
            {
                Point s1 = new Point(earX - 6.0, baseY - 10.5);
                Point s2 = new Point(earX + 6.5, baseY - 6.5);
                dc.DrawLine(stitchPen, s1, s2);
                DrawStitchTicksAlongLine(dc, s1, s2, 2, 2.0, stitchPen);
            }
        }

        private void DrawSoftClothDrapes(DrawingContext dc, double cx, double crownY, double hemY, double halfSkirt, double dragLag, double c, double sinY, PetAppearance a, double flutter, int seamDir)
        {
            // 1. Soft vertical cloth drape shading flutes along the rounded lower skirt
            var foldBrush = new SolidColorBrush(Color.FromArgb(88, a.SheetShadow.R, a.SheetShadow.G, a.SheetShadow.B));
            double[] offsets = new[] { -0.50, 0.02, 0.46 };
            for (int i = 0; i < offsets.Length; i++)
            {
                double ox = cx + offsets[i] * halfSkirt + dragLag * 0.55 + sinY * 4.0;
                double foldTopY = crownY + 46.0 + (i == 1 ? 6.0 : 0.0);
                var wedge = new StreamGeometry();
                using (var ctx = wedge.Open())
                {
                    ctx.BeginFigure(new Point(ox, foldTopY), true, true);
                    ctx.QuadraticBezierTo(new Point(ox - 5.5 + flutter * 0.6, (foldTopY + hemY) * 0.55), new Point(ox - 8.0 + dragLag * 0.2, hemY + 3.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ox, hemY + 5.5), new Point(ox + 7.5 + dragLag * 0.2, hemY + 3.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ox + 3.0, (foldTopY + hemY) * 0.55), new Point(ox, foldTopY), true, true);
                }
                wedge.Freeze();
                dc.DrawGeometry(foldBrush, null, wedge);
            }

            // 2. Delicate soft diagonal cloak wrap fold (just like the subtle wrap shadow in the close-up!)
            if (c > -0.22)
            {
                double vis = c > 0.15 ? 1.0 : Math.Max(0.0, (c + 0.22) / 0.37);
                if (vis > 0.05)
                {
                    double sx1 = cx + seamDir * (29.0 - sinY * seamDir * 7.0);
                    double sy1 = crownY + 36.0;
                    double sx2 = cx - seamDir * (26.0 - dragLag * 0.6);
                    double sy2 = hemY + 1.5;

                    // Soft feathery underside shadow along the diagonal cloth overlap
                    var wrapShadow = new StreamGeometry();
                    using (var ctx = wrapShadow.Open())
                    {
                        ctx.BeginFigure(new Point(sx1, sy1), true, true);
                        ctx.QuadraticBezierTo(new Point((sx1 + sx2) * 0.5, (sy1 + sy2) * 0.5 + 2.0), new Point(sx2, sy2), true, true);
                        ctx.LineTo(new Point(sx2 + seamDir * 9.0, sy2 + 3.0), true, true);
                        ctx.QuadraticBezierTo(new Point((sx1 + sx2) * 0.5 + seamDir * 6.0, (sy1 + sy2) * 0.5 + 7.0), new Point(sx1, sy1), true, true);
                    }
                    wrapShadow.Freeze();
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(95 * vis), a.SheetShadow.R, a.SheetShadow.G, a.SheetShadow.B)), null, wrapShadow);

                    // Subtle fine fold line + tiny gentle stitch marks (clean & delicate, never heavy!)
                    Pen softFoldPen = MakePen(Color.FromArgb((byte)(135 * vis), a.StitchColor.R, a.StitchColor.G, a.StitchColor.B), 1.35);
                    Point p1 = new Point(sx1, sy1);
                    Point p2 = new Point(sx2, sy2);
                    dc.DrawLine(softFoldPen, p1, p2);
                    DrawStitchTicksAlongLine(dc, p1, p2, 4, 2.0, MakePen(Color.FromArgb((byte)(100 * vis), a.StitchColor.R, a.StitchColor.G, a.StitchColor.B), 1.1));
                }
            }
        }

        private static void DrawStitchTicksAlongLine(DrawingContext dc, Point a, Point b, int count, double tickHalfLen, Pen pen)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0) return;
            double nx = -dy / len * tickHalfLen;
            double ny = dx / len * tickHalfLen;

            for (int i = 1; i <= count; i++)
            {
                double t = (double)i / (count + 1);
                double px = a.X + dx * t;
                double py = a.Y + dy * t;
                dc.DrawLine(pen, new Point(px - nx, py - ny), new Point(px + nx, py + ny));
            }
        }

        private void DrawFace(DrawingContext dc, double fx, double fy, double scaleX, double alpha, double sinY, double c, RenderSnapshot s, PetAppearance a, Pen outline)
        {
            if (alpha < 0.99) dc.PushOpacity(alpha);
            dc.PushTransform(new ScaleTransform(scaleX, 1.0, fx, fy));

            double eyeSep = 12.0;
            double eyeY = fy - 2.0;
            var eyeBrush = new SolidColorBrush(a.EyeColor);

            // Subtle blush when greeting or spinning happily
            if (s.BlushIntensity > 0.05 || s.State == PetBehaviorState.Greet)
            {
                double ba = Math.Max(s.BlushIntensity, s.State == PetBehaviorState.Greet ? 0.85 : 0.0);
                Color bc = Color.FromArgb((byte)(a.CheekColor.A * ba), a.CheekColor.R, a.CheekColor.G, a.CheekColor.B);
                var blushBrush = new RadialGradientBrush(bc, Color.FromArgb(0, bc.R, bc.G, bc.B));
                dc.DrawEllipse(blushBrush, null, new Point(fx - 17.5, fy + 4.5), 7.0, 4.2);
                dc.DrawEllipse(blushBrush, null, new Point(fx + 17.5, fy + 4.5), 7.0, 4.2);
            }

            if (s.State == PetBehaviorState.Sleep)
            {
                // Peaceful sleeping closed eyes
                Pen sleepPen = MakePen(a.EyeColor, 2.0);
                DrawCurvedEye(dc, fx - eyeSep, eyeY + 1.0, false, sleepPen);
                DrawCurvedEye(dc, fx + eyeSep, eyeY + 1.0, false, sleepPen);
                dc.DrawEllipse(eyeBrush, null, new Point(fx, fy + 5.0), 1.8, 1.4);
            }
            else if (s.State == PetBehaviorState.Dizzy)
            {
                // Rotating spiral @_@ eyes after turbo spin
                Pen spiralPen = MakePen(a.EyeColor, 1.75);
                DrawSpiralEye(dc, fx - eyeSep, eyeY, s.Time * 6.5, spiralPen);
                DrawSpiralEye(dc, fx + eyeSep, eyeY, -s.Time * 6.5, spiralPen);
                DrawWavyMouth(dc, fx, fy + 6.5, MakePen(a.EyeColor, 1.7));
            }
            else if (s.State == PetBehaviorState.Dragged)
            {
                // Iconic pitiful crying Carlton from Image 2!
                DrawTearyPoutFace(dc, fx, fy, eyeSep, s.Time, a, eyeBrush);
            }
            else if (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance || s.State == PetBehaviorState.RecallDash)
            {
                Pen spinEyePen = MakePen(a.EyeColor, 2.15);
                if (s.SpinCombo >= 2 || Math.Abs(s.SpinVelocity) > 13.0 || s.State == PetBehaviorState.RecallDash)
                {
                    // Iconic Bilibili >_< squeezed-shut V-eyes + tiny squiggly mouth!
                    DrawChevronEye(dc, fx - eyeSep, eyeY, 1, spinEyePen);
                    DrawChevronEye(dc, fx + eyeSep, eyeY, -1, spinEyePen);
                    DrawWavyMouth(dc, fx, fy + 5.5, MakePen(a.EyeColor, 1.65));
                }
                else
                {
                    // Calm adorable • ω • battle orbit face!
                    DrawDotEye(dc, fx - eyeSep, eyeY, s.LookX, s.LookY, eyeBrush);
                    DrawDotEye(dc, fx + eyeSep, eyeY, s.LookX, s.LookY, eyeBrush);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(195, a.EyeColor.R, a.EyeColor.G, a.EyeColor.B)), null, new Point(fx, fy + 2.2), 2.3, 1.5);
                    DrawCuteOmegaSmile(dc, fx, fy + 5.6, MakePen(a.EyeColor, 1.75));
                }
            }
            else if (s.State == PetBehaviorState.Greet)
            {
                Pen happyPen = MakePen(a.EyeColor, 2.1);
                DrawCurvedEye(dc, fx - eyeSep, eyeY, true, happyPen);
                DrawCurvedEye(dc, fx + eyeSep, eyeY, true, happyPen);
                DrawMiniSmile(dc, fx, fy + 4.5, MakePen(a.EyeColor, 1.75));
            }
            else
            {
                // Idle / Walk / Stacked — respects mood & profile snout!
                if (s.BlinkAmount > 0.55)
                {
                    Pen blinkPen = MakePen(a.EyeColor, 1.9);
                    DrawCurvedEye(dc, fx - eyeSep, eyeY + 0.5, false, blinkPen);
                    DrawCurvedEye(dc, fx + eyeSep, eyeY + 0.5, false, blinkPen);
                    dc.DrawEllipse(eyeBrush, null, new Point(fx, fy + 4.0), 1.9, 1.4);
                }
                else if (a.BaseMood == DefaultMood.Teary)
                {
                    DrawTearyPoutFace(dc, fx, fy, eyeSep, s.Time, a, eyeBrush);
                }
                else if (a.BaseMood == DefaultMood.Deadpan)
                {
                    // Image 2 top-right: calm half-lidded cool puppy gaze!
                    DrawHalfLiddedEye(dc, fx - eyeSep, eyeY, s.LookX, a);
                    DrawHalfLiddedEye(dc, fx + eyeSep, eyeY, s.LookX, a);
                    dc.DrawEllipse(eyeBrush, null, new Point(fx + sinY * 2.5, fy + 4.2), 2.3, 1.7);
                }
                else
                {
                    // Classic close-up face: crisp vertical oval eyes + soft tiny nose + plump wide ω puppy smile!
                    DrawDotEye(dc, fx - eyeSep, eyeY, s.LookX, s.LookY, eyeBrush);
                    DrawDotEye(dc, fx + eyeSep, eyeY, s.LookX, s.LookY, eyeBrush);
                    if (a.IsWolfVariant)
                    {
                        DrawDotEye(dc, fx, eyeY - 10.5, s.LookX, s.LookY, eyeBrush);
                    }
                    // Tiny soft nose + adorable wide ω smile (just like the close-up screenshot!)
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(195, a.EyeColor.R, a.EyeColor.G, a.EyeColor.B)), null, new Point(fx, fy + 2.2), 2.3, 1.5);
                    if (c > 0.35)
                    {
                        DrawCuteOmegaSmile(dc, fx, fy + 5.6, MakePen(a.EyeColor, 1.75));
                    }
                }
            }

            dc.Pop(); // Scale
            if (alpha < 0.99) dc.Pop();
        }

        private void DrawDotEye(DrawingContext dc, double x, double y, double lookX, double lookY, Brush brush)
        {
            // Signature oval 0-shaped cute minimal eye from Image 1 & game sprite
            dc.DrawEllipse(brush, null, new Point(x + lookX * 1.4, y + lookY * 1.1), 2.8, 3.8);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), null, new Point(x + lookX * 1.4 - 0.8, y + lookY * 1.1 - 1.3), 1.0, 1.2);
        }

        private void DrawHalfLiddedEye(DrawingContext dc, double x, double y, double lookX, PetAppearance a)
        {
            Pen p = MakePen(a.EyeColor, 1.9);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(94, 96, 78)), p, new Point(x + lookX * 1.2, y + 1.0), 3.0, 2.4);
            // Flat upper eyelid
            dc.DrawLine(p, new Point(x - 4.2, y - 0.8), new Point(x + 4.2, y - 0.8));
        }

        private void DrawTearyPoutFace(DrawingContext dc, double fx, double fy, double eyeSep, double time, PetAppearance a, Brush eyeBrush)
        {
            Pen p = MakePen(a.EyeColor, 1.9);
            double eyeY = fy - 1.5;

            // Droopy pitiful puppy brows / pinched sad eyes (Image 2 top-left!)
            dc.DrawLine(p, new Point(fx - eyeSep - 4.0, eyeY + 1.8), new Point(fx - eyeSep + 3.5, eyeY - 2.0));
            dc.DrawLine(p, new Point(fx + eyeSep - 3.5, eyeY - 2.0), new Point(fx + eyeSep + 4.0, eyeY + 1.8));

            // Tiny sad doggy nose + upturned frown '^'
            dc.DrawEllipse(eyeBrush, null, new Point(fx, fy + 2.2), 2.3, 1.6);
            var frown = new StreamGeometry();
            using (var ctx = frown.Open())
            {
                ctx.BeginFigure(new Point(fx - 4.8, fy + 9.0), false, false);
                ctx.QuadraticBezierTo(new Point(fx, fy + 4.5), new Point(fx + 4.8, fy + 9.0), true, true);
            }
            frown.Freeze();
            dc.DrawGeometry(null, p, frown);

            // Big iconic shiny white teardrops streaming from eyes (Image 2!)
            double pulse = 1.0 + Math.Sin(time * 9.0) * 0.14;
            DrawShinyTear(dc, fx - eyeSep - 1.5, eyeY + 3.5, 4.8 * pulse, a.OutlineColor);
            DrawShinyTear(dc, fx + eyeSep + 1.5, eyeY + 3.2, 4.2 * (2.0 - pulse), a.OutlineColor);
        }

        private static void DrawShinyTear(DrawingContext dc, double x, double y, double len, Color outlineCol)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x, y), true, true);
                ctx.BezierTo(new Point(x - len * 0.55, y + len * 1.15), new Point(x + len * 0.55, y + len * 1.15), new Point(x, y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(Brushes.White, MakePen(Color.FromArgb(185, outlineCol.R, outlineCol.G, outlineCol.B), 1.25), g);
        }

        private void DrawCurvedEye(DrawingContext dc, double x, double y, bool archUp, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - 4.4, y), false, false);
                ctx.QuadraticBezierTo(new Point(x, y + (archUp ? -5.0 : 4.5)), new Point(x + 4.4, y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawChevronEye(DrawingContext dc, double x, double y, int dir, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - dir * 4.2, y - 3.6), false, false);
                ctx.LineTo(new Point(x + dir * 3.8, y), true, true);
                ctx.LineTo(new Point(x - dir * 4.2, y + 3.6), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawSpiralEye(DrawingContext dc, double x, double y, double rot, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                bool first = true;
                for (int i = 0; i <= 24; i++)
                {
                    double t = i / 24.0;
                    double ang = rot + t * Math.PI * 3.4;
                    double rad = t * 5.0;
                    Point pt = new Point(x + Math.Cos(ang) * rad, y + Math.Sin(ang) * rad);
                    if (first) { ctx.BeginFigure(pt, false, false); first = false; }
                    else ctx.LineTo(pt, true, true);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawMiniSmile(DrawingContext dc, double x, double y, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - 3.8, y), false, false);
                ctx.QuadraticBezierTo(new Point(x, y + 3.2), new Point(x + 3.8, y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawCuteOmegaSmile(DrawingContext dc, double x, double y, Pen pen)
        {
            // Plump wide ω puppy smile matching the close-up Carlton screenshot!
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - 7.5, y), false, false);
                ctx.QuadraticBezierTo(new Point(x - 3.8, y + 4.2), new Point(x, y + 0.3), true, true);
                ctx.QuadraticBezierTo(new Point(x + 3.8, y + 4.2), new Point(x + 7.5, y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawWavyMouth(DrawingContext dc, double x, double y, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - 5.5, y), false, false);
                ctx.BezierTo(new Point(x - 2.2, y - 3.2), new Point(x + 2.2, y + 3.2), new Point(x + 5.5, y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawGroundShadow(DrawingContext dc, double cx, double y, double shadowScale)
        {
            double rx = 34.0 * shadowScale;
            double ry = 9.0 * shadowScale;
            byte alpha = (byte)(Math.Max(22, Math.Min(92, 74 * shadowScale)));
            Color col = Color.FromArgb(alpha, 34, 38, 48);
            var brush = new RadialGradientBrush(col, Color.FromArgb(0, col.R, col.G, col.B));
            dc.DrawEllipse(brush, null, new Point(cx, y), rx, ry);
        }

        private void DrawMorpheusFloorRipples(DrawingContext dc, double cx, double y, double time, double absSpin, int combo, PetAppearance a)
        {
            // Signature thin concentric white & cyan ripple rings from Morpheus's recall field!
            double intensity = Math.Min(1.0, absSpin / 14.0);
            int rings = combo >= 2 ? 3 : 2;
            for (int i = 0; i < rings; i++)
            {
                double phase = (time * 1.15 + i / (double)rings) % 1.0;
                double rx = 28.0 + phase * (34.0 + intensity * 14.0);
                double ry = rx * 0.28;
                byte alpha = (byte)((1.0 - phase) * (120 + intensity * 85));
                Color col = (i % 2 == 0)
                    ? Color.FromArgb(alpha, 255, 255, 255)
                    : Color.FromArgb(alpha, a.TrailCyan.R, a.TrailCyan.G, a.TrailCyan.B);
                dc.DrawEllipse(null, MakePen(col, 1.5), new Point(cx, y), rx, ry);
            }
        }

        private void DrawSpinVortexStreaks(DrawingContext dc, double cx, double cy, double time, double absSpin, int combo, PetAppearance a)
        {
            // Translucent pale cyan & white horizontal vortex blur arcs (matches Bilibili spin blur!)
            double strength = Math.Min(1.0, (absSpin - 4.0) / 14.0);
            int count = combo >= 3 ? 4 : 2;

            for (int i = 0; i < count; i++)
            {
                double yOff = (i - (count - 1) * 0.5) * 16.0;
                double phase = time * (12.0 + combo * 2.5) + i * 2.2;
                double rx = 44.0 + (i % 2) * 7.0 + strength * 8.0;
                double ry = 9.5;
                double a1 = phase;
                double a2 = phase + 1.45 + strength * 0.85;

                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    Point p1 = new Point(cx + Math.Cos(a1) * rx, cy + yOff + Math.Sin(a1) * ry);
                    Point p2 = new Point(cx + Math.Cos(a2) * rx, cy + yOff + Math.Sin(a2) * ry);
                    ctx.BeginFigure(p1, false, false);
                    ctx.ArcTo(p2, new Size(rx, ry), 0, false, SweepDirection.Clockwise, true, true);
                }
                g.Freeze();

                byte alpha = (byte)(75 + strength * 130);
                Color col = (i % 2 == 0)
                    ? Color.FromArgb(alpha, a.TrailCyan.R, a.TrailCyan.G, a.TrailCyan.B)
                    : Color.FromArgb(alpha, 255, 255, 255);
                dc.DrawGeometry(null, MakePen(col, 2.2 + combo * 0.3), g);
            }
        }

        private void DrawDizzyStars(DrawingContext dc, double cx, double cy, double time, Color starCol, Color outlineCol)
        {
            for (int i = 0; i < 3; i++)
            {
                double ang = time * 4.5 + i * (Math.PI * 2.0 / 3.0);
                double sx = cx + Math.Cos(ang) * 26.0;
                double sy = cy + Math.Sin(ang) * 7.5;
                DrawHollowFourPointStar(dc, sx, sy, 6.2, starCol, outlineCol, ang);
            }
        }

        private void DrawParticles(DrawingContext dc, List<PetParticle> list, bool backgroundOnly)
        {
            if (list == null || list.Count == 0) return;

            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                bool isBg = (p.Kind == ParticleKind.RippleRing || p.Kind == ParticleKind.DustPuff);
                if (isBg != backgroundOnly) continue;

                double t = Math.Max(0.0, Math.Min(1.0, p.Life / p.MaxLife));
                double fade = t < 0.18 ? (t / 0.18) : (t > 0.68 ? (1.0 - t) / 0.32 : 1.0);
                byte alpha = (byte)(Math.Max(0, Math.Min(255, fade * p.Color.A)));
                Color col = Color.FromArgb(alpha, p.Color.R, p.Color.G, p.Color.B);

                switch (p.Kind)
                {
                    case ParticleKind.HollowStar:
                        DrawHollowFourPointStar(dc, p.X, p.Y, p.Size * (0.75 + 0.35 * fade), col, Color.FromArgb((byte)(alpha * 0.7), 62, 68, 78), p.Rotation);
                        break;
                    case ParticleKind.PlusSparkle:
                        DrawPlusSparkle(dc, p.X, p.Y, p.Size, col);
                        break;
                    case ParticleKind.Heart:
                        DrawHeart(dc, p.X, p.Y, p.Size * (0.8 + 0.3 * fade), col);
                        break;
                    case ParticleKind.SleepZ:
                        DrawTextGlyph(dc, "Z", p.X, p.Y, p.Size, col);
                        break;
                    case ParticleKind.RippleRing:
                        double r = p.Size * (0.45 + 1.35 * t);
                        dc.DrawEllipse(null, MakePen(col, Math.Max(1.0, 2.2 * (1.0 - t))), new Point(p.X, p.Y), r, r * 0.30);
                        break;
                    case ParticleKind.DustPuff:
                        double dr = p.Size * (0.6 + 0.8 * t);
                        dc.DrawEllipse(new SolidColorBrush(col), null, new Point(p.X, p.Y), dr, dr * 0.72);
                        break;
                    case ParticleKind.TearDrop:
                        DrawShinyTear(dc, p.X, p.Y, p.Size, Color.FromArgb(alpha, 70, 80, 92));
                        break;
                }
            }
        }

        private void DrawCustomSkin(DrawingContext dc, RenderSnapshot s, double cx, double groundY)
        {
            var frames = (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance) && _customSkin.SpinFrames.Count > 0
                ? _customSkin.SpinFrames
                : (_customSkin.IdleFrames.Count > 0 ? _customSkin.IdleFrames : _customSkin.SpinFrames);
            if (frames.Count == 0) return;

            double fps = (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance) ? 14.0 + s.SpinCombo * 4.0 : 10.0;
            int frameIdx = ((int)(s.Time * fps)) % frames.Count;
            if (frameIdx < 0) frameIdx = 0;
            BitmapSource img = frames[frameIdx];

            double maxDim = 132.0;
            double ratio = Math.Min(maxDim / img.PixelWidth, maxDim / img.PixelHeight);
            double w = img.PixelWidth * ratio;
            double h = img.PixelHeight * ratio;

            double spinScaleX = frames.Count == 1 ? Math.Cos(s.Yaw) : (Math.Sin(s.Yaw) < -0.15 ? -1.0 : 1.0);
            if (Math.Abs(spinScaleX) < 0.15) spinScaleX = spinScaleX >= 0 ? 0.15 : -0.15;

            dc.PushTransform(new TranslateTransform(0.0, -s.JumpOffset));
            dc.PushTransform(new RotateTransform(s.TiltDeg, cx, groundY - h * 0.45));
            dc.PushTransform(new ScaleTransform(s.ScaleX * spinScaleX, s.ScaleY, cx, groundY));
            dc.DrawImage(img, new Rect(cx - w * 0.5, groundY - h, w, h));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private void DrawSpeechBubble(DrawingContext dc, RenderSnapshot s, double cx, double y)
        {
            if (y < 22.0) y = 22.0;
            dc.PushOpacity(s.BubbleAlpha);

            var ft = new FormattedText(
                s.BubbleText,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                12.0,
                new SolidColorBrush(Color.FromRgb(56, 64, 74)),
                1.0);

            double padX = 10.0;
            double padY = 5.0;
            double w = ft.Width + padX * 2.0;
            double h = ft.Height + padY * 2.0;
            double left = cx - w * 0.5;
            double top = y - h;

            var bg = new SolidColorBrush(Color.FromArgb(244, 250, 253, 255));
            var border = MakePen(Color.FromRgb(116, 178, 198), 1.6);

            dc.DrawRoundedRectangle(bg, border, new Rect(left, top, w, h), 10.0, 10.0);

            var tri = new StreamGeometry();
            using (var ctx = tri.Open())
            {
                ctx.BeginFigure(new Point(cx - 5.0, top + h - 1.0), true, true);
                ctx.LineTo(new Point(cx, top + h + 5.5), true, true);
                ctx.LineTo(new Point(cx + 5.0, top + h - 1.0), true, true);
            }
            tri.Freeze();
            dc.DrawGeometry(bg, border, tri);
            dc.DrawLine(MakePen(Color.FromArgb(244, 250, 253, 255), 2.2), new Point(cx - 4.0, top + h - 0.5), new Point(cx + 4.0, top + h - 0.5));

            dc.DrawText(ft, new Point(left + padX, top + padY));
            dc.Pop();
        }

        private static void DrawHollowFourPointStar(DrawingContext dc, double cx, double cy, double r, Color strokeCol, Color shadowCol, double rotRad)
        {
            double inner = r * 0.30;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int i = 0; i < 8; i++)
                {
                    double ang = rotRad + i * Math.PI * 0.25;
                    double rad = (i % 2 == 0) ? r : inner;
                    Point pt = new Point(cx + Math.Cos(ang) * rad, cy + Math.Sin(ang) * rad);
                    if (i == 0) ctx.BeginFigure(pt, true, true);
                    else ctx.LineTo(pt, true, true);
                }
            }
            g.Freeze();
            // Crisp hollow 4-point star just like Morpheus's skill sparkles in final_step_553.png!
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(strokeCol.A * 0.28), strokeCol.R, strokeCol.G, strokeCol.B)), MakePen(shadowCol, 2.4), g);
            dc.DrawGeometry(null, MakePen(strokeCol, 1.5), g);
        }

        private static void DrawPlusSparkle(DrawingContext dc, double x, double y, double r, Color col)
        {
            Pen p = MakePen(col, 1.6);
            dc.DrawLine(p, new Point(x - r, y), new Point(x + r, y));
            dc.DrawLine(p, new Point(x, y - r), new Point(x, y + r));
        }

        private static void DrawHeart(DrawingContext dc, double cx, double cy, double r, Color color)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx, cy + r * 0.75), true, true);
                ctx.BezierTo(new Point(cx - r * 1.2, cy), new Point(cx - r * 0.9, cy - r * 0.95), new Point(cx, cy - r * 0.25), true, true);
                ctx.BezierTo(new Point(cx + r * 0.9, cy - r * 0.95), new Point(cx + r * 1.2, cy), new Point(cx, cy + r * 0.75), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(new SolidColorBrush(color), null, g);
        }

        private static void DrawTextGlyph(DrawingContext dc, string text, double x, double y, double size, Color color)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal),
                size,
                new SolidColorBrush(color),
                1.0);
            dc.DrawText(ft, new Point(x - ft.Width * 0.5, y - ft.Height * 0.5));
        }

        private static Color BlendColor(Color a, Color b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        private static Pen MakePen(Color col, double thickness)
        {
            var p = new Pen(new SolidColorBrush(col), thickness);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            return p;
        }
    }
}
