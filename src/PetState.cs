using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace CarltonDesktopPet
{
    public enum PetBehaviorState
    {
        Idle,
        Walk,
        Spin,
        Dizzy,
        Dragged,
        Falling,
        RecallDash,
        Sleep,
        Stacked,
        OrbitDance,
        Greet
    }

    public enum PetStyleMode
    {
        ClassicGhost,   // Default: Authentic snow-white stitched ghost-sheet Carlton (1~3 identical classic look)
        ExpressiveTrio, // Authentic white Carltons with distinct default moods (dot-eyes / teary / deadpan)
        IncludeWolf     // #3 wears a dark charcoal 3-eyed ghost-sheet easter egg
    }

    public enum DefaultMood
    {
        DotEyes, // Image 1 & in-game battle idle: 0 . 0 / • . •
        Teary,   // Image 2 top-left & bottom: pitiful puppy brows + shiny white tears
        Deadpan  // Image 2 top-right: slightly sleepy cool half-lidded gaze
    }

    public class PetAppearance
    {
        public string Name { get; set; }
        public Color SheetHighlight { get; set; }
        public Color SheetMid { get; set; }
        public Color SheetShadow { get; set; }
        public Color OutlineColor { get; set; }
        public Color StitchColor { get; set; }
        public Color UnderbodyColor { get; set; }
        public Color UnderbodyHighlight { get; set; }
        public Color EyeColor { get; set; }
        public Color CheekColor { get; set; }
        public Color TrailCyan { get; set; }
        public Color SparkleGold { get; set; }
        public DefaultMood BaseMood { get; set; }
        public bool MirrorSeam { get; set; }
        public bool IsWolfVariant { get; set; }

        public static PetAppearance Create(int index, PetStyleMode mode)
        {
            if (mode == PetStyleMode.IncludeWolf && index == 2)
            {
                return WolfSheet();
            }

            DefaultMood mood = DefaultMood.DotEyes;
            string name = index == 0 ? "卡尔顿" : ("卡尔顿 " + (index + 1) + "号");

            if (mode == PetStyleMode.ExpressiveTrio)
            {
                switch (index % 3)
                {
                    case 0: mood = DefaultMood.DotEyes; name = "卡尔顿·豆豆眼"; break;
                    case 1: mood = DefaultMood.Teary;   name = "卡尔顿·委屈哭哭"; break;
                    default: mood = DefaultMood.Deadpan; name = "卡尔顿·淡定狗"; break;
                }
            }

            return new PetAppearance
            {
                Name = name,
                SheetHighlight = Color.FromRgb(252, 252, 250), // Soft warm-milky snow white
                SheetMid = Color.FromRgb(236, 238, 236),       // Soft plush cloth mid-tone
                SheetShadow = Color.FromRgb(194, 200, 206),    // Gentle soft cool-gray shadow
                OutlineColor = Color.FromRgb(56, 60, 68),      // Clean soft charcoal outline
                StitchColor = Color.FromRgb(148, 154, 162),    // Delicate subtle fold/stitch tone
                UnderbodyColor = Color.FromRgb(50, 52, 62),    // Soft dark charcoal paws & underside
                UnderbodyHighlight = Color.FromRgb(82, 86, 100),
                EyeColor = Color.FromRgb(52, 54, 62),
                CheekColor = Color.FromArgb(120, 244, 152, 168),
                TrailCyan = Color.FromRgb(132, 224, 246),      // Morpheus cyan-teal skill trail
                SparkleGold = Color.FromRgb(255, 242, 158),    // Hollow 4-point yellow-white star
                BaseMood = mood,
                MirrorSeam = (index % 2 == 1),
                IsWolfVariant = false
            };
        }

        private static PetAppearance WolfSheet()
        {
            return new PetAppearance
            {
                Name = "黑床单沃尔夫",
                SheetHighlight = Color.FromRgb(66, 68, 82),
                SheetMid = Color.FromRgb(46, 48, 60),
                SheetShadow = Color.FromRgb(30, 31, 40),
                OutlineColor = Color.FromRgb(18, 19, 26),
                StitchColor = Color.FromRgb(138, 142, 162),
                UnderbodyColor = Color.FromRgb(22, 22, 30),
                UnderbodyHighlight = Color.FromRgb(48, 50, 66),
                EyeColor = Color.FromRgb(255, 232, 126),
                CheekColor = Color.FromArgb(120, 226, 108, 138),
                TrailCyan = Color.FromRgb(132, 224, 246),
                SparkleGold = Color.FromRgb(255, 232, 132),
                BaseMood = DefaultMood.DotEyes,
                MirrorSeam = false,
                IsWolfVariant = true
            };
        }
    }

    public enum ParticleKind
    {
        HollowStar,   // Signature hollow 4-point yellow/white star from Morpheus skill
        PlusSparkle,  // Tiny crisp white '+' sparkle during recall/spawn
        Heart,
        SleepZ,
        RippleRing,   // Concentric thin white/cyan ripple ring from Morpheus recall
        DustPuff,
        TearDrop
    }

    public class PetParticle
    {
        public ParticleKind Kind;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Size;
        public double Life;
        public double MaxLife;
        public double Rotation;
        public double RotationSpeed;
        public Color Color;
    }

    public class AppConfig
    {
        public int PetCount = 3;
        public double Scale = 1.0;
        public bool Topmost = true;
        public bool AutoWander = true;
        public bool ContinuousHuddleSpin = false;
        public bool SoundEnabled = true;
        public bool ShowBubbles = true;
        public PetStyleMode StyleMode = PetStyleMode.ClassicGhost;
    }
}
