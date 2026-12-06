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
            double clothFlutter = Math.Sin(s.Time * (4.6 + spinFactor * 12.0));
            double dragLag = Math.Max(-13.0, Math.Min(13.0, -s.VelocityX * 0.026));

            // Official Arknights Spine style: clean airy edge (NOT heavy black marker outline!),
            // with a subtle slate-gray border so white cloth stays crisp on light wallpapers,
            // and a crisp fine dark accent line where the right ear tucks behind the round dome.
            Pen softEdgePen = MakePen(
                a.IsWolfVariant ? Color.FromRgb(22, 24, 32) : Color.FromArgb(165, 138, 146, 156),
                1.35);
            Pen facePen = MakePen(a.OutlineColor, 1.85);
            Pen stitchPen = MakePen(Color.FromArgb(195, 136, 140, 152), 1.55);

            double crownY = groundY - 78.0 - breath * 1.0;
            double hemY = groundY - 15.0;
            if (s.State == PetBehaviorState.Sleep)
            {
                crownY += 7.0;
                hemY = groundY - 6.0;
            }

            // --- A. Dark slate-purple underbody & two wide-set pointed feet beneath the sheet ---
            DrawUnderbodyAndLegs(dc, cx, groundY, hemY, c, sinY, s, a, spinFactor, dragLag);

            // --- B. Back ear tucked behind the round dome (right ear in front view, matching official sprite!) ---
            double earSpan = 19.5 * Math.Abs(c) + 5.0 * Math.Abs(sinY);
            double leftEarX = cx - earSpan;
            double rightEarX = cx + earSpan;
            bool sleepy = (s.State == PetBehaviorState.Sleep);
            double earH = sleepy ? 17.5 : 22.5;
            bool leftEarBehind = sinY > 0.20;
            int seamDir = a.MirrorSeam ? -1 : 1;

            // Right ear sits cleanly behind the dome line (just like media_1796557639856_90bcc9ea.jpg!)
            // When turning right (leftEarBehind), left ear goes behind instead.
            if (!leftEarBehind)
            {
                DrawBackSpriteEar(dc, rightEarX, crownY + 8.0, 1, earH, a, softEdgePen);
            }
            else
            {
                DrawBackSpriteEar(dc, leftEarX, crownY + 8.0, -1, earH, a, softEdgePen);
            }

            // --- C. Sleek clean A-line ghost-sheet body with seamless front ear (exact official silhouette!) ---
            double halfSkirt = 43.0 + spinFactor * 10.0 + (s.State == PetBehaviorState.Sleep ? 4.5 : 0.0);
            double headHalfW = 24.5;

            double waveAmp = 2.0 + spinFactor * 3.2 + (s.State == PetBehaviorState.Dragged ? 2.5 : 0.0);
            double w1 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0)) * waveAmp;
            double w2 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0) + 2.1) * waveAmp;
            double w3 = Math.Sin(s.Time * (4.2 + spinFactor * 11.0) + 4.2) * waveAmp;

            Color hiCol = s.RecallGlow > 0.05 ? BlendColor(a.SheetHighlight, a.TrailCyan, s.RecallGlow * 0.45) : a.SheetHighlight;
            Color midCol = s.RecallGlow > 0.05 ? BlendColor(a.SheetMid, a.TrailCyan, s.RecallGlow * 0.35) : a.SheetMid;
            Color shCol = a.SheetShadow;

            var sheetGrad = new LinearGradientBrush();
            sheetGrad.StartPoint = new Point(0.45, 0.05);
            sheetGrad.EndPoint = new Point(0.55, 0.98);
            sheetGrad.GradientStops.Add(new GradientStop(hiCol, 0.0));
            sheetGrad.GradientStops.Add(new GradientStop(hiCol, 0.48));
            sheetGrad.GradientStops.Add(new GradientStop(midCol, 0.80));
            sheetGrad.GradientStops.Add(new GradientStop(shCol, 1.0));

            Point hemL = new Point(cx - halfSkirt + dragLag, hemY - 2.5 + w1 * 0.45);
            Point hemML = new Point(cx - halfSkirt * 0.45 + dragLag * 0.65, hemY + 4.2 + w2 * 0.35);
            Point hemMid = new Point(cx + dragLag * 0.4, hemY + 3.2 - w1 * 0.3);
            Point hemMR = new Point(cx + halfSkirt * 0.48 + dragLag * 0.65, hemY + 4.8 + w3 * 0.35);
            Point hemR = new Point(cx + halfSkirt + dragLag, hemY - 1.5 + w2 * 0.45);

            // Build clean A-line cloak with ONE seamless ear on the near side & smooth rounded dome crown
            var sheetGeo = new StreamGeometry();
            using (var ctx = sheetGeo.Open())
            {
                ctx.BeginFigure(hemL, true, true);

                if (!leftEarBehind)
                {
                    Point lShoulder = new Point(cx - headHalfW - 2.0, crownY + 14.0);
                    Point lEarTip = new Point(leftEarX - 3.5, crownY - earH);
                    Point lEarInner = new Point(leftEarX + 11.0, crownY + 1.5);
                    Point rDomeSide = new Point(cx + headHalfW + 1.5, crownY + 15.0);

                    ctx.QuadraticBezierTo(
                        new Point(cx - halfSkirt * 0.72 + dragLag * 0.4, (hemY + crownY) * 0.52),
                        lShoulder, true, true);
                    ctx.QuadraticBezierTo(new Point(leftEarX - 5.5, crownY - earH * 0.32), lEarTip, true, true);
                    ctx.QuadraticBezierTo(new Point(leftEarX + 4.5, crownY - earH * 0.50), lEarInner, true, true);

                    ctx.BezierTo(
                        new Point(cx + 4.0, crownY - 2.0),
                        new Point(cx + headHalfW - 1.0, crownY + 3.0),
                        rDomeSide, true, true);

                    ctx.QuadraticBezierTo(
                        new Point(cx + halfSkirt * 0.74 + dragLag * 0.4, (hemY + crownY) * 0.52),
                        hemR, true, true);
                }
                else
                {
                    Point lDomeSide = new Point(cx - headHalfW - 1.5, crownY + 15.0);
                    Point rEarInner = new Point(rightEarX - 11.0, crownY + 1.5);
                    Point rEarTip = new Point(rightEarX + 3.5, crownY - earH);
                    Point rShoulder = new Point(cx + headHalfW + 2.0, crownY + 14.0);

                    ctx.QuadraticBezierTo(
                        new Point(cx - halfSkirt * 0.74 + dragLag * 0.4, (hemY + crownY) * 0.52),
                        lDomeSide, true, true);
                    ctx.BezierTo(
                        new Point(cx - headHalfW + 1.0, crownY + 3.0),
                        new Point(cx - 4.0, crownY - 2.0),
                        rEarInner, true, true);
                    ctx.QuadraticBezierTo(new Point(rightEarX - 4.5, crownY - earH * 0.50), rEarTip, true, true);
                    ctx.QuadraticBezierTo(new Point(rightEarX + 5.5, crownY - earH * 0.32), rShoulder, true, true);
                    ctx.QuadraticBezierTo(
                        new Point(cx + halfSkirt * 0.72 + dragLag * 0.4, (hemY + crownY) * 0.52),
                        hemR, true, true);
                }

                // Soft painterly draped bottom hem waves
                ctx.QuadraticBezierTo(new Point((hemR.X + hemMR.X) * 0.5, hemY + 5.5 + w3 * 0.3), hemMR, true, true);
                ctx.QuadraticBezierTo(new Point((hemMR.X + hemMid.X) * 0.5, hemY + 2.0 - w2 * 0.3), hemMid, true, true);
                ctx.QuadraticBezierTo(new Point((hemMid.X + hemML.X) * 0.5, hemY + 6.2 + w1 * 0.3), hemML, true, true);
                ctx.QuadraticBezierTo(new Point((hemML.X + hemL.X) * 0.5, hemY + 2.2 - w3 * 0.3), hemL, true, true);
            }
            sheetGeo.Freeze();

            // Draw filled cloak with delicate airy edge
            dc.DrawGeometry(sheetGrad, softEdgePen, sheetGeo);

            // --- D. Painterly vertical fold shadows + signature diagonal stitch clipped strictly inside cloak ---
            dc.PushClip(sheetGeo);
            DrawOfficialClothShadingAndSeams(dc, cx, crownY, hemY, halfSkirt, leftEarX, rightEarX, earH, dragLag, c, sinY, a, clothFlutter, stitchPen, leftEarBehind, seamDir);
            dc.Pop();

            // --- E. True 3D protruding puppy snout mound under the white sheet (for 3/4 & side profiles!) ---
            // As Carlton rotates toward +-90 deg, the snout (radius ~33px) pushes cleanly PAST the head contour
            // (radius ~24.5px) with a plump white cloth bump and soft curved under-snout shadow!
            double sideAmount = Math.Abs(sinY);
            double faceY = crownY + 21.5;
            if (sideAmount > 0.28 && c > -0.35)
            {
                Draw3DProtrudingSnoutMound(dc, cx, faceY, s.Yaw, sinY, c, hiCol, midCol, shCol, softEdgePen);
            }

            // --- F. True 3D parallax face (eyes on head radius 23, nose protruding on snout radius 32.5!) ---
            if (c > -0.32)
            {
                DrawFace3D(dc, cx, faceY, s.Yaw, sinY, c, s, a, facePen);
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
                // Official slate-purple pointed stubby foot matching sprite cutout!
                ctx.BeginFigure(new Point(x - 8.5, topY - 1.5), true, true);
                ctx.QuadraticBezierTo(new Point(x - 4.5, topY + 8.0), new Point(x + side * 2.0, topY + 13.0), true, true);
                ctx.QuadraticBezierTo(new Point(x + 6.0, topY + 8.0), new Point(x + 8.5, topY - 1.5), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(fill, outline, g);
            dc.DrawEllipse(highlight, null, new Point(x - 1.0, topY + 3.5), 2.4, 2.8);
            dc.Pop();
        }

        private void DrawBackSpriteEar(DrawingContext dc, double earX, double baseY, int side, double earH, PetAppearance a, Pen softEdgePen)
        {
            // Gently shaded back ear so the bright white dome naturally reads in front without a harsh black line
            var earGrad = new LinearGradientBrush(a.SheetMid, a.SheetShadow, 90.0);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                Point baseInner = new Point(earX - side * 12.0, baseY + 1.0);
                Point baseOuter = new Point(earX + side * 8.0, baseY + 14.0);
                Point tip = new Point(earX + side * 6.5, baseY - earH - 5.0);

                ctx.BeginFigure(baseInner, true, true);
                ctx.QuadraticBezierTo(new Point(earX - side * 3.0, baseY - earH * 0.55), tip, true, true);
                ctx.QuadraticBezierTo(new Point(earX + side * 9.0, baseY - earH * 0.25), baseOuter, true, true);
                ctx.LineTo(baseInner, true, true);
            }
            g.Freeze();
            dc.DrawGeometry(earGrad, softEdgePen, g);
        }

        private void DrawOfficialClothShadingAndSeams(DrawingContext dc, double cx, double crownY, double hemY, double halfSkirt, double leftEarX, double rightEarX, double earH, double dragLag, double c, double sinY, PetAppearance a, double flutter, Pen stitchPen, bool leftEarBehind, int seamDir)
        {
            // 1. Painterly left-side & lower-skirt cool-gray vertical cloth fold shadows (exact match to official cutout!)
            var leftFoldBrush = new LinearGradientBrush(
                Color.FromArgb(0, a.SheetShadow.R, a.SheetShadow.G, a.SheetShadow.B),
                Color.FromArgb(145, a.SheetShadow.R, a.SheetShadow.G, a.SheetShadow.B),
                90.0);
            var leftFold = new StreamGeometry();
            using (var ctx = leftFold.Open())
            {
                ctx.BeginFigure(new Point(cx - 24.0, crownY + 14.0), true, true);
                ctx.QuadraticBezierTo(new Point(cx - 32.0 + dragLag * 0.4, (crownY + hemY) * 0.55), new Point(cx - halfSkirt + 2.0 + dragLag, hemY - 2.0), true, true);
                ctx.QuadraticBezierTo(new Point(cx - 22.0 + dragLag * 0.6, hemY + 4.0), new Point(cx - 10.0 + dragLag * 0.5, hemY + 3.0), true, true);
                ctx.QuadraticBezierTo(new Point(cx - 14.0, crownY + 36.0), new Point(cx - 24.0, crownY + 14.0), true, true);
            }
            leftFold.Freeze();
            dc.DrawGeometry(leftFoldBrush, null, leftFold);

            // Subtle lower-right fold shading
            var rightFold = new StreamGeometry();
            using (var ctx = rightFold.Open())
            {
                ctx.BeginFigure(new Point(cx + 12.0, crownY + 44.0), true, true);
                ctx.QuadraticBezierTo(new Point(cx + 10.0 + flutter * 0.5, (crownY + hemY) * 0.72), new Point(cx + 8.0 + dragLag * 0.4, hemY + 3.5), true, true);
                ctx.LineTo(new Point(cx + 22.0 + dragLag * 0.5, hemY + 4.0), true, true);
                ctx.QuadraticBezierTo(new Point(cx + 18.0, crownY + 52.0), new Point(cx + 12.0, crownY + 44.0), true, true);
            }
            rightFold.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(95, a.SheetShadow.R, a.SheetShadow.G, a.SheetShadow.B)), null, rightFold);

            // 2. Signature front seams (ear stitch + diagonal stitched seam + slender purple-charcoal hem slit!)
            if (c > -0.20)
            {
                double vis = c > 0.15 ? 1.0 : Math.Max(0.0, (c + 0.20) / 0.35);
                if (vis < 0.05) return;
                if (vis < 0.99) dc.PushOpacity(vis);

                // Ear-base horizontal stitch across the seamless near ear (matching official sprite!)
                double earSX = !leftEarBehind ? leftEarX : rightEarX;
                Point e1 = new Point(earSX - 7.0, crownY - earH * 0.40);
                Point e2 = new Point(earSX + 8.0, crownY - earH * 0.26);
                dc.DrawLine(stitchPen, e1, e2);
                DrawStitchTicksAlongLine(dc, e1, e2, 3, 2.6, stitchPen);

                // Clean diagonal stitch line from right mid-edge down to lower-left hem!
                double sx1 = cx + seamDir * (29.0 - sinY * seamDir * 6.0);
                double sy1 = crownY + 28.0;
                double sx2 = cx - seamDir * (22.0 - dragLag * 0.6);
                double sy2 = hemY + 3.0;

                Point p1 = new Point(sx1, sy1);
                Point p2 = new Point(sx2, sy2);
                dc.DrawLine(stitchPen, p1, p2);
                DrawStitchTicksAlongLine(dc, p1, p2, 5, 3.2, stitchPen);

                // Slender dark slate-purple hem slit at the lower-left end of the seam!
                var slit = new StreamGeometry();
                using (var ctx = slit.Open())
                {
                    ctx.BeginFigure(new Point(sx2 - seamDir * 5.0, sy2 + 2.5), true, true);
                    ctx.LineTo(new Point(sx2 + seamDir * 11.0, sy2 - 8.5), true, true);
                    ctx.LineTo(new Point(sx2 + seamDir * 2.5, sy2 + 1.2), true, true);
                }
                slit.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(106, 98, 118)), null, slit);

                if (vis < 0.99) dc.Pop();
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

        private void Draw3DProtrudingSnoutMound(DrawingContext dc, double cx, double faceY, double yaw, double sinY, double c, Color hiCol, Color midCol, Color shCol, Pen softEdgePen)
        {
            // Smooth fade-in as Carlton turns past ~18 deg toward side profile, peaking at +-90 deg
            double sideStrength = Math.Min(1.0, (Math.Abs(sinY) - 0.28) / 0.52);
            if (c < -0.10) sideStrength *= Math.Max(0.0, (c + 0.35) / 0.25);
            if (sideStrength <= 0.02) return;

            double dir = Math.Sign(sinY);
            // Snout protrudes cleanly outward to radius ~34px (past the 24.5px cheek contour!)
            double tipX = cx + sinY * 34.5;
            double baseX = cx + dir * 19.5;
            double snoutY = faceY + 2.8;

            // 1. Plump protruding white cloth muzzle bump blending seamlessly from the cheek
            var moundGrad = new LinearGradientBrush(hiCol, midCol, 90.0);
            var mound = new StreamGeometry();
            using (var ctx = mound.Open())
            {
                Point pTop = new Point(baseX, snoutY - 8.5);
                Point pTip = new Point(tipX, snoutY - 0.5);
                Point pChin = new Point(baseX + dir * 2.5, snoutY + 11.5);

                ctx.BeginFigure(pTop, true, true);
                ctx.BezierTo(
                    new Point(baseX + dir * 7.5 * sideStrength, snoutY - 7.0),
                    new Point(tipX + dir * 1.8 * sideStrength, snoutY - 4.8),
                    pTip, true, true);
                ctx.BezierTo(
                    new Point(tipX + dir * 1.2 * sideStrength, snoutY + 5.8),
                    new Point(baseX + dir * 9.5 * sideStrength, snoutY + 10.5),
                    pChin, true, true);
                ctx.LineTo(pTop, true, true);
            }
            mound.Freeze();
            dc.DrawGeometry(moundGrad, null, mound);

            // 2. Soft volumetric under-snout cloth shadow curving underneath the protruding muzzle (just like Image 2 top-right!)
            var underShadow = new StreamGeometry();
            using (var ctx = underShadow.Open())
            {
                ctx.BeginFigure(new Point(tipX - dir * 1.0, snoutY + 2.5), true, true);
                ctx.QuadraticBezierTo(
                    new Point((tipX + baseX) * 0.5 + dir * 2.0, snoutY + 9.5),
                    new Point(baseX + dir * 2.0, snoutY + 12.2), true, true);
                ctx.QuadraticBezierTo(
                    new Point((tipX + baseX) * 0.5, snoutY + 5.5),
                    new Point(tipX - dir * 1.0, snoutY + 2.5), true, true);
            }
            underShadow.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(135 * sideStrength), shCol.R, shCol.G, shCol.B)), null, underShadow);

            // 3. Delicate outer cloth edge ONLY on the protruding snout silhouette (not on the inner seam!)
            var outerArc = new StreamGeometry();
            using (var ctx = outerArc.Open())
            {
                Point pTop = new Point(cx + dir * 24.5, snoutY - 7.2);
                Point pTip = new Point(tipX, snoutY - 0.5);
                Point pBot = new Point(cx + dir * 25.0, snoutY + 9.2);
                ctx.BeginFigure(pTop, false, false);
                ctx.BezierTo(
                    new Point(cx + dir * (24.5 + 4.5 * sideStrength), snoutY - 6.2),
                    new Point(tipX + dir * 1.8 * sideStrength, snoutY - 4.8),
                    pTip, true, true);
                ctx.BezierTo(
                    new Point(tipX + dir * 1.2 * sideStrength, snoutY + 5.5),
                    new Point(cx + dir * (25.0 + 4.5 * sideStrength), snoutY + 8.5),
                    pBot, true, true);
            }
            outerArc.Freeze();
            dc.DrawGeometry(null, softEdgePen, outerArc);
        }

        private void DrawFace3D(DrawingContext dc, double cx, double fy, double yaw, double sinY, double c, RenderSnapshot s, PetAppearance a, Pen outline)
        {
            // True 3D cylindrical projection:
            // - Left/Right eyes sit on head sphere at radius 23.0, azimuth +-0.47 rad
            // - Nose protrudes FARTHER OUT on snout radius 33.2, azimuth 0 rad -> true 3D parallax!
            const double eyeRadius = 23.0;
            const double eyeAzimuth = 0.47;
            const double snoutRadius = 33.2;
            const double mouthRadius = 28.5;

            double lAngle = yaw - eyeAzimuth;
            double rAngle = yaw + eyeAzimuth;
            double lVis = Math.Cos(lAngle);
            double rVis = Math.Cos(rAngle);
            double lEyeX = cx + Math.Sin(lAngle) * eyeRadius;
            double rEyeX = cx + Math.Sin(rAngle) * eyeRadius;
            double eyeY = fy - 2.0;

            double noseX = cx + sinY * snoutRadius;
            double noseY = fy + 1.6;
            double mouthX = cx + sinY * mouthRadius;
            double mouthY = fy + 5.4;

            // Smooth alpha for front features near profile (mouth tucks cleanly away at pure 90-deg side profile)
            double noseAlpha = c >= -0.02 ? 1.0 : Math.Max(0.0, (c + 0.30) / 0.28);
            double mouthAlpha = c >= 0.30 ? 1.0 : Math.Max(0.0, (c - 0.12) / 0.18);
            double mouthScaleX = 0.35 + 0.65 * Math.Max(0.0, c);
            var eyeBrush = new SolidColorBrush(a.EyeColor);

            // Subtle blush on visible cheeks
            if (s.BlushIntensity > 0.05 || s.State == PetBehaviorState.Greet)
            {
                double ba = Math.Max(s.BlushIntensity, s.State == PetBehaviorState.Greet ? 0.85 : 0.0);
                Color bc = Color.FromArgb((byte)(a.CheekColor.A * ba), a.CheekColor.R, a.CheekColor.G, a.CheekColor.B);
                var blushBrush = new RadialGradientBrush(bc, Color.FromArgb(0, bc.R, bc.G, bc.B));
                if (lVis > 0.15) dc.DrawEllipse(blushBrush, null, new Point(lEyeX - 4.0 * lVis, fy + 4.5), 6.0 * lVis, 3.8);
                if (rVis > 0.15) dc.DrawEllipse(blushBrush, null, new Point(rEyeX + 4.0 * rVis, fy + 4.5), 6.0 * rVis, 3.8);
            }

            // 1. Draw each eye independently at its true 3D projected X & foreshortening!
            Action<double, double, int> drawOneEye = (ex, vis, side) =>
            {
                if (vis <= 0.10) return;
                double eAlpha = vis >= 0.30 ? 1.0 : (vis - 0.10) / 0.20;
                double eScaleX = 0.45 + 0.55 * vis;
                if (eAlpha < 0.99) dc.PushOpacity(eAlpha);
                dc.PushTransform(new ScaleTransform(eScaleX, 1.0, ex, eyeY));

                if (s.State == PetBehaviorState.Sleep)
                {
                    DrawCurvedEye(dc, ex, eyeY + 1.0, false, MakePen(a.EyeColor, 2.0));
                }
                else if (s.State == PetBehaviorState.Dizzy)
                {
                    DrawSpiralEye(dc, ex, eyeY, side < 0 ? s.Time * 6.5 : -s.Time * 6.5, MakePen(a.EyeColor, 1.75));
                }
                else if (s.State == PetBehaviorState.Dragged || (s.State != PetBehaviorState.Spin && s.State != PetBehaviorState.OrbitDance && s.State != PetBehaviorState.RecallDash && s.State != PetBehaviorState.Greet && s.BlinkAmount <= 0.55 && a.BaseMood == DefaultMood.Teary))
                {
                    Pen p = MakePen(a.EyeColor, 1.9);
                    if (side < 0) dc.DrawLine(p, new Point(ex - 4.0, eyeY + 2.0), new Point(ex + 3.5, eyeY - 1.8));
                    else dc.DrawLine(p, new Point(ex - 3.5, eyeY - 1.8), new Point(ex + 4.0, eyeY + 2.0));
                    double pulse = 1.0 + Math.Sin(s.Time * 9.0 + side) * 0.14;
                    DrawShinyTear(dc, ex + side * 1.5, eyeY + 3.5, 4.6 * pulse, a.OutlineColor);
                }
                else if (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance || s.State == PetBehaviorState.RecallDash)
                {
                    if (s.SpinCombo >= 2 || Math.Abs(s.SpinVelocity) > 13.0 || s.State == PetBehaviorState.RecallDash)
                        DrawChevronEye(dc, ex, eyeY, side < 0 ? 1 : -1, MakePen(a.EyeColor, 2.15));
                    else
                        DrawDotEye(dc, ex, eyeY, s.LookX, s.LookY, eyeBrush);
                }
                else if (s.State == PetBehaviorState.Greet)
                {
                    DrawCurvedEye(dc, ex, eyeY, true, MakePen(a.EyeColor, 2.1));
                }
                else if (s.BlinkAmount > 0.55)
                {
                    DrawCurvedEye(dc, ex, eyeY + 0.5, false, MakePen(a.EyeColor, 1.9));
                }
                else if (a.BaseMood == DefaultMood.Deadpan)
                {
                    DrawHalfLiddedEye(dc, ex, eyeY, s.LookX, a);
                }
                else
                {
                    DrawDotEye(dc, ex, eyeY, s.LookX, s.LookY, eyeBrush);
                }

                dc.Pop();
                if (eAlpha < 0.99) dc.Pop();
            };

            drawOneEye(lEyeX, lVis, -1);
            drawOneEye(rEyeX, rVis, 1);

            if (a.IsWolfVariant && c > 0.15 && s.State != PetBehaviorState.Sleep && s.State != PetBehaviorState.Spin && s.State != PetBehaviorState.OrbitDance && s.State != PetBehaviorState.Dizzy && s.State != PetBehaviorState.Dragged)
            {
                DrawDotEye(dc, cx + sinY * 22.0, eyeY - 10.5, s.LookX, s.LookY, eyeBrush);
            }

            // 2. Draw mouth (slightly recessed under the protruding snout)
            if (mouthAlpha > 0.05)
            {
                if (mouthAlpha < 0.99) dc.PushOpacity(mouthAlpha);
                dc.PushTransform(new ScaleTransform(mouthScaleX, 1.0, mouthX, mouthY));

                if (s.State == PetBehaviorState.Dizzy ||
                    ((s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance || s.State == PetBehaviorState.RecallDash) &&
                     (s.SpinCombo >= 2 || Math.Abs(s.SpinVelocity) > 13.0 || s.State == PetBehaviorState.RecallDash)))
                {
                    DrawWavyMouth(dc, mouthX, mouthY, MakePen(a.EyeColor, 1.65));
                }
                else if (s.State == PetBehaviorState.Dragged || (s.State != PetBehaviorState.Sleep && s.State != PetBehaviorState.Greet && a.BaseMood == DefaultMood.Teary))
                {
                    var frown = new StreamGeometry();
                    using (var ctx = frown.Open())
                    {
                        ctx.BeginFigure(new Point(mouthX - 4.6, mouthY + 2.8), false, false);
                        ctx.QuadraticBezierTo(new Point(mouthX, mouthY - 1.5), new Point(mouthX + 4.6, mouthY + 2.8), true, true);
                    }
                    frown.Freeze();
                    dc.DrawGeometry(null, MakePen(a.EyeColor, 1.85), frown);
                }
                else if (s.State == PetBehaviorState.Sleep)
                {
                    // Peaceful tiny sleeping mouth
                }
                else if (s.State == PetBehaviorState.Greet)
                {
                    DrawMiniSmile(dc, mouthX, mouthY - 0.5, MakePen(a.EyeColor, 1.8));
                }
                else if (a.BaseMood != DefaultMood.Deadpan || s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance)
                {
                    DrawCuteOmegaSmile(dc, mouthX, mouthY, MakePen(a.EyeColor, 1.9));
                }

                dc.Pop();
                if (mouthAlpha < 0.99) dc.Pop();
            }

            // 3. Draw 3D protruding puppy nose RIGHT ON THE TIP of the snout!
            // In front view: cute compact puppy nose. In 3/4 & side profile: sits proudly at the protruding snout tip!
            if (noseAlpha > 0.05 && s.State != PetBehaviorState.Dizzy)
            {
                bool isTurboChevron = (s.State == PetBehaviorState.Spin || s.State == PetBehaviorState.OrbitDance || s.State == PetBehaviorState.RecallDash) &&
                                      (s.SpinCombo >= 2 || Math.Abs(s.SpinVelocity) > 13.0 || s.State == PetBehaviorState.RecallDash);
                if (!isTurboChevron)
                {
                    if (noseAlpha < 0.99) dc.PushOpacity(noseAlpha);
                    double sideRatio = Math.Abs(sinY);
                    if (sideRatio > 0.55)
                    {
                        // Side-profile 3D nose button sitting right on the protruding white snout tip (Image 2 top-right!)
                        double dir = Math.Sign(sinY);
                        dc.DrawEllipse(eyeBrush, null, new Point(noseX - dir * 1.2, noseY + 0.2), 2.1, 1.9);
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), null, new Point(noseX - dir * 1.7, noseY - 0.5), 0.7, 0.6);
                    }
                    else
                    {
                        DrawPuppyNose(dc, noseX, noseY, eyeBrush, a.SheetShadow);
                    }
                    if (noseAlpha < 0.99) dc.Pop();
                }
            }
        }

        private void DrawDotEye(DrawingContext dc, double x, double y, double lookX, double lookY, Brush brush)
        {
            // Minimalist charcoal vertical pill eye matching official Carlton sprite cutout!
            dc.DrawEllipse(brush, null, new Point(x + lookX * 1.4, y + lookY * 1.1), 2.9, 4.6);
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

        private void DrawPuppyNose(DrawingContext dc, double x, double y, Brush noseBrush, Color shadeCol)
        {
            // Whisper-soft tiny curved cloth bump hint right above the nose (no muddy gray bar!)
            var hint = new StreamGeometry();
            using (var ctx = hint.Open())
            {
                ctx.BeginFigure(new Point(x - 4.2, y - 0.6), false, false);
                ctx.QuadraticBezierTo(new Point(x, y - 2.3), new Point(x + 4.2, y - 0.6), true, true);
            }
            hint.Freeze();
            dc.DrawGeometry(null, MakePen(Color.FromArgb(95, shadeCol.R, shadeCol.G, shadeCol.B), 1.15), hint);

            // Compact, cute rounded-inverted-triangle puppy nose
            var nose = new StreamGeometry();
            using (var ctx = nose.Open())
            {
                ctx.BeginFigure(new Point(x - 2.3, y - 0.3), true, true);
                ctx.QuadraticBezierTo(new Point(x, y - 0.8), new Point(x + 2.3, y - 0.3), true, true);
                ctx.QuadraticBezierTo(new Point(x + 1.2, y + 1.8), new Point(x, y + 2.0), true, true);
                ctx.QuadraticBezierTo(new Point(x - 1.2, y + 1.8), new Point(x - 2.3, y - 0.3), true, true);
            }
            nose.Freeze();
            dc.DrawGeometry(noseBrush, null, nose);
        }

        private void DrawCuteOmegaSmile(DrawingContext dc, double x, double y, Pen pen)
        {
            // Compact, crisp, happy ω puppy smile nestled right beneath the nose!
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x - 6.8, y - 0.2), false, false);
                ctx.QuadraticBezierTo(new Point(x - 3.4, y + 3.4), new Point(x, y - 0.2), true, true);
                ctx.QuadraticBezierTo(new Point(x + 3.4, y + 3.4), new Point(x + 6.8, y - 0.2), true, true);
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
