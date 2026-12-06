using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CarltonDesktopPet
{
    public class PetWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        private readonly PetManager _manager;
        private readonly CarltonCanvas _canvas;
        private readonly Random _rng;
        private readonly List<PetParticle> _particles = new List<PetParticle>();

        public int PetIndex { get; private set; }
        public PetAppearance Appearance { get; private set; }
        public PetBehaviorState State { get; private set; }

        // Stack relationship (for "卡尔顿叠叠乐")
        public PetWindow StackedOn { get; set; }
        public PetWindow StackedAbove { get; set; }

        // Position & physics (in DIPs, representing pet foot anchor on screen)
        public double FootX { get; private set; }
        public double FootY { get; private set; }
        public double Vx { get; set; }
        public double Vy { get; set; }

        // Animation & behavior state
        private double _scale = 1.0;
        private double _time;
        private double _stateTimer;
        private double _yaw;
        private double _targetYaw;
        private double _spinVelocity;
        private int _spinCombo;
        private double _scaleX = 1.0;
        private double _scaleY = 1.0;
        private double _tiltDeg;
        private double _jumpOffset;
        private double _walkPhase;
        private int _walkDir = 1;
        private double _blinkTimer = 2.4;
        private double _blinkAmount;
        private double _lookX;
        private double _lookY;
        private double _blushIntensity;
        private double _recallGlow;
        private double _sleepZTimer;
        private double _spinSparkleTimer;
        private double _tearTimer;

        // Orbit dance parameters (tight 3D carousel huddle like in-game!)
        private double _orbitCenterX;
        private double _orbitCenterY;
        private double _orbitAngle;
        private double _orbitRadius;
        private double _orbitAngularSpeed = 3.2;
        private double _orbitSelfSpinExtra;
        private bool _orbitInfinite;
        private double _depthScale = 1.0;

        // Speech bubble
        private string _bubbleText;
        private double _bubbleTimer;
        private double _bubbleDuration;

        // Drag tracking
        private bool _pointerDown;
        private bool _isDragging;
        private Point _dragStartCursor;
        private double _dragAnchorOffsetX;
        private double _dragAnchorOffsetY;
        private Point _lastDragCursor;
        private DateTime _lastDragTime;
        private double _smoothDragVx;
        private double _smoothDragVy;

        private bool _useCustomSkin;

        public PetWindow(PetManager manager, int index, PetAppearance appearance, double scale, bool topmost, CustomSkinFrames customSkin)
        {
            _manager = manager;
            PetIndex = index;
            Appearance = appearance;
            _rng = new Random(Guid.NewGuid().GetHashCode());

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = topmost;
            Title = appearance.Name;

            _canvas = new CarltonCanvas();
            _canvas.SetCustomSkin(customSkin);
            Content = _canvas;

            ApplyScale(scale);

            Rect work = SystemParameters.WorkArea;
            double startX = work.Right - 180.0 - index * 135.0;
            if (startX < work.Left + 100.0) startX = work.Left + 120.0 + index * 110.0;
            FootX = startX;
            FootY = work.Bottom;
            SyncWindowPosition();

            State = PetBehaviorState.Idle;
            _stateTimer = 1.5 + _rng.NextDouble() * 2.5;
            _recallGlow = 0.85;
            SpawnPlusSparkles(5);

            MouseLeftButtonDown += OnMouseLeftDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseLeftUp;
            MouseRightButtonUp += OnMouseRightUp;
            MouseDown += OnAnyMouseDown;
        }

        public void SetAppearance(PetAppearance appearance)
        {
            Appearance = appearance;
            Title = appearance.Name;
        }

        public void SetCustomSkin(CustomSkinFrames skin, bool enabled)
        {
            _canvas.SetCustomSkin(skin);
            _useCustomSkin = enabled;
        }

        public void ApplyScale(double scale)
        {
            _scale = scale;
            _canvas.LayoutTransform = new ScaleTransform(scale, scale);
            Width = CarltonCanvas.BaseSize * scale;
            Height = CarltonCanvas.BaseSize * scale;
            SyncWindowPosition();
        }

        public void SetFootPosition(double x, double y)
        {
            FootX = x;
            FootY = y;
            SyncWindowPosition();
        }

        private void SyncWindowPosition()
        {
            Left = FootX - 110.0 * _scale;
            Top = FootY - 186.0 * _scale;
        }

        public void ShowBubble(string text, double duration = 2.0)
        {
            if (!_manager.Config.ShowBubbles) return;
            _bubbleText = text;
            _bubbleTimer = duration;
            _bubbleDuration = duration;
        }

        public void TriggerSpin(bool isUserClick, bool silent = false)
        {
            UnstackSelf();

            if (State == PetBehaviorState.Spin)
            {
                _spinCombo = Math.Min(5, _spinCombo + 1);
            }
            else
            {
                _spinCombo = 1;
            }

            State = PetBehaviorState.Spin;
            double dir = (_spinVelocity >= 0) ? 1.0 : -1.0;
            if (Math.Abs(_spinVelocity) < 0.5) dir = _rng.Next(2) == 0 ? 1.0 : -1.0;

            // Smooth upright 360 turntable spin speed, accelerating sharply on rapid clicks!
            double baseSpeed = 8.8 + (_spinCombo - 1) * 4.5;
            _spinVelocity = dir * baseSpeed;
            _stateTimer = 2.4 + _spinCombo * 0.52;

            _scaleX = 1.14;
            _scaleY = 0.87;
            _jumpOffset = Math.Max(_jumpOffset, 10.0 + _spinCombo * 2.5);

            if (!silent)
            {
                SoundEngine.PlaySpin(_spinCombo >= 3);
            }

            SpawnRippleRing();
            SpawnBurstParticles(ParticleKind.HollowStar, 3 + _spinCombo, Appearance.SparkleGold);

            if (isUserClick)
            {
                if (_spinCombo == 1) ShowBubble(Pick("转圈圈~♪", "咕噜噜转~", "立式转圈！"), 1.8);
                else if (_spinCombo == 2) ShowBubble(">_< 加速转圈！", 1.7);
                else if (_spinCombo == 3) ShowBubble("莫菲丝别转啦 >_<", 1.8);
                else if (_spinCombo >= 4) ShowBubble("超频卡尔顿陀螺！！✦", 1.9);
            }
        }

        public void TriggerRecallDash()
        {
            UnstackSelf();
            State = PetBehaviorState.RecallDash;
            _stateTimer = 0.95;
            _recallGlow = 1.0;
            Vy = -430.0;
            Vx = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (180.0 + _rng.NextDouble() * 140.0);
            _spinVelocity = Math.Sign(Vx) * 16.0;
            _spinCombo = 2;
            _scaleX = 0.82;
            _scaleY = 1.22;

            SoundEngine.PlayPop();
            SpawnRippleRing();
            SpawnPlusSparkles(7);
            SpawnBurstParticles(ParticleKind.HollowStar, 6, Appearance.SparkleGold);
            ShowBubble(Pick("莫菲丝召回！✦", "咻——复现！", ">_< 飞回来了"), 2.0);
        }

        public void TriggerSleep(bool silent = false)
        {
            UnstackSelf();
            State = PetBehaviorState.Sleep;
            _stateTimer = 20.0 + _rng.NextDouble() * 15.0;
            _spinVelocity = 0.0;
            _spinCombo = 0;
            _targetYaw = 0.0;
            _scaleX = 1.12;
            _scaleY = 0.88;
            if (!silent) SoundEngine.PlaySleep();
            ShowBubble(Pick("呼呼...哄睡模式", "盖好小床单睡觉...", "Zzz..."), 2.4);
        }

        public void WakeUp(bool scatter = false)
        {
            UnstackSelf();
            if (scatter)
            {
                Vy = -300.0 - _rng.NextDouble() * 130.0;
                Vx = (_rng.NextDouble() - 0.5) * 310.0;
                State = PetBehaviorState.Falling;
                _spinVelocity = (_rng.Next(2) == 0 ? 1 : -1) * 9.5;
                _recallGlow = 0.65;
                ShowBubble("散开转咯~✦", 1.7);
            }
            else
            {
                State = PetBehaviorState.Idle;
                _stateTimer = 2.0 + _rng.NextDouble() * 2.0;
                _spinVelocity = 0.0;
                _spinCombo = 0;
                _scaleX = 0.92;
                _scaleY = 1.10;
                ShowBubble("醒来啦~", 1.5);
            }
            SpawnPlusSparkles(5);
        }

        public void StartOrbitDance(double centerX, double centerY, double initialAngle, double radius, double duration, bool infinite = false, int comboLevel = 1)
        {
            UnstackSelf();
            State = PetBehaviorState.OrbitDance;
            _orbitCenterX = centerX;
            _orbitCenterY = centerY;
            _orbitAngle = initialAngle;
            _orbitRadius = radius;
            _orbitInfinite = infinite;
            _stateTimer = duration;
            _spinCombo = Math.Max(1, Math.Min(4, comboLevel));
            _orbitAngularSpeed = 3.1 + (_spinCombo - 1) * 1.15;
            _orbitSelfSpinExtra = 0.0;
            _recallGlow = 0.72;
            // Drive spin visual velocity for cloth flare & vortex streaks
            _spinVelocity = 6.5 + (_spinCombo - 1) * 3.8;
            SpawnRippleRing();
            SpawnPlusSparkles(5);
            if (_spinCombo == 1) ShowBubble(Pick("围在一起转~♪", "贴贴转圈圈~", "莫菲丝召回！"), 2.0);
            else if (_spinCombo == 2) ShowBubble("加速围圈！>_<", 1.8);
            else ShowBubble("卡尔顿漩涡！！✦", 1.9);
        }

        public void BoostOrbitDance(int comboLevel, double extendDuration)
        {
            if (State != PetBehaviorState.OrbitDance) return;
            _spinCombo = Math.Max(1, Math.Min(4, comboLevel));
            _orbitAngularSpeed = 3.1 + (_spinCombo - 1) * 1.15;
            _spinVelocity = 6.5 + (_spinCombo - 1) * 3.8;
            if (!_orbitInfinite)
            {
                _stateTimer = Math.Max(_stateTimer, extendDuration);
            }
            _scaleX = 1.12;
            _scaleY = 0.89;
            SpawnRippleRing();
            SpawnBurstParticles(ParticleKind.HollowStar, 3 + _spinCombo, Appearance.SparkleGold);
            if (_spinCombo == 2) ShowBubble("转快点转快点~♪", 1.7);
            else if (_spinCombo == 3) ShowBubble(">_< 停不下来啦！", 1.8);
            else ShowBubble("超频围圈大漩涡！！✦", 1.9);
        }

        public void UpdateOrbitCenter(double centerX, double centerY, double radius, bool infinite)
        {
            _orbitCenterX = centerX;
            _orbitCenterY = centerY;
            _orbitRadius = radius;
            _orbitInfinite = infinite;
        }

        public int CurrentSpinCombo { get { return _spinCombo; } }

        public void TriggerGreet(double faceDirX)
        {
            if (State != PetBehaviorState.Walk && State != PetBehaviorState.Idle) return;
            State = PetBehaviorState.Greet;
            _stateTimer = 1.5;
            _targetYaw = faceDirX >= 0 ? 0.55 : -0.55;
            _blushIntensity = 1.0;
            _scaleX = 1.12;
            _scaleY = 0.90;
            _jumpOffset = 9.0;
            SpawnBurstParticles(ParticleKind.Heart, 3, Color.FromArgb(235, 248, 138, 168));
            ShowBubble(Pick("贴贴~♥", "蹭蹭小床单~", "卡尔顿贴贴♪"), 1.6);
        }

        public void AttachToStack(PetWindow targetBase)
        {
            if (targetBase == null || targetBase == this) return;

            PetWindow top = targetBase;
            while (top.StackedAbove != null && top.StackedAbove != this)
            {
                top = top.StackedAbove;
            }
            if (top == this) return;

            UnstackSelf();
            StackedOn = top;
            top.StackedAbove = this;

            State = PetBehaviorState.Stacked;
            Vx = 0;
            Vy = 0;
            _spinVelocity = 0;
            _spinCombo = 0;
            _scaleX = 1.20;
            _scaleY = 0.80;
            top._scaleX = 1.15;
            top._scaleY = 0.85;

            SoundEngine.PlayStack();
            SpawnBurstParticles(ParticleKind.HollowStar, 5, Appearance.SparkleGold);
            ShowBubble(Pick("卡尔顿堆叠+1！", "叠罗汉成功✦", "踩在头顶啦~"), 2.1);
        }

        public void UnstackSelf()
        {
            if (StackedOn != null)
            {
                if (StackedOn.StackedAbove == this) StackedOn.StackedAbove = null;
                StackedOn = null;
            }
            if (StackedAbove != null)
            {
                PetWindow upper = StackedAbove;
                StackedAbove = null;
                upper.StackedOn = null;
                if (upper.State == PetBehaviorState.Stacked)
                {
                    upper.State = PetBehaviorState.Falling;
                    upper.Vy = -180.0;
                    upper.Vx = (_rng.NextDouble() - 0.5) * 160.0;
                    upper.ShowBubble("呀！塌掉啦~", 1.5);
                }
            }
        }

        public void Tick(double dt, bool autoWander)
        {
            _time += dt;
            Rect work = SystemParameters.WorkArea;

            double spring = Math.Min(1.0, dt * 11.0);
            _scaleX += (1.0 - _scaleX) * spring;
            _scaleY += (1.0 - _scaleY) * spring;
            if (State != PetBehaviorState.OrbitDance)
            {
                _depthScale += (1.0 - _depthScale) * spring;
            }
            _blushIntensity = Math.Max(0.0, _blushIntensity - dt * 0.45);
            _recallGlow = Math.Max(0.0, _recallGlow - dt * 1.45);

            if (_jumpOffset > 0.0 && State != PetBehaviorState.RecallDash && State != PetBehaviorState.OrbitDance)
            {
                _jumpOffset = Math.Max(0.0, _jumpOffset - dt * 42.0);
            }

            if (_bubbleTimer > 0.0)
            {
                _bubbleTimer -= dt;
                if (_bubbleTimer <= 0.0) _bubbleText = null;
            }

            UpdateBlink(dt);
            UpdateEyeGaze(dt);

            switch (State)
            {
                case PetBehaviorState.Idle:
                    UpdateIdle(dt, work, autoWander);
                    break;
                case PetBehaviorState.Walk:
                    UpdateWalk(dt, work, autoWander);
                    break;
                case PetBehaviorState.Spin:
                    UpdateSpin(dt, work);
                    break;
                case PetBehaviorState.Dizzy:
                    UpdateDizzy(dt, work);
                    break;
                case PetBehaviorState.Dragged:
                    UpdateDragged(dt);
                    break;
                case PetBehaviorState.Falling:
                case PetBehaviorState.RecallDash:
                    UpdatePhysicsAir(dt, work);
                    break;
                case PetBehaviorState.Sleep:
                    UpdateSleep(dt, work);
                    break;
                case PetBehaviorState.Stacked:
                    UpdateStacked(dt);
                    break;
                case PetBehaviorState.OrbitDance:
                    UpdateOrbitDance(dt, work);
                    break;
                case PetBehaviorState.Greet:
                    UpdateGreet(dt);
                    break;
            }

            UpdateParticles(dt);
            SyncWindowPosition();

            double floorDist = Math.Max(0.0, work.Bottom - FootY);
            double totalAlt = floorDist + _jumpOffset;
            double shadowScale = Math.Max(0.32, 1.0 - totalAlt / 340.0);

            double bubbleAlpha = 0.0;
            if (!string.IsNullOrEmpty(_bubbleText) && _bubbleDuration > 0)
            {
                double elapsed = _bubbleDuration - _bubbleTimer;
                if (elapsed < 0.16) bubbleAlpha = elapsed / 0.16;
                else if (_bubbleTimer < 0.35) bubbleAlpha = Math.Max(0.0, _bubbleTimer / 0.35);
                else bubbleAlpha = 1.0;
            }

            double visualVx = (State == PetBehaviorState.Dragged) ? _smoothDragVx : Vx;
            if (State == PetBehaviorState.Walk) visualVx = _walkDir * 60.0;

            _canvas.UpdateSnapshot(new RenderSnapshot
            {
                Appearance = Appearance,
                State = State,
                Time = _time,
                Yaw = _yaw,
                SpinVelocity = _spinVelocity,
                SpinCombo = _spinCombo,
                ScaleX = _scaleX * _depthScale,
                ScaleY = _scaleY * _depthScale,
                TiltDeg = _tiltDeg,
                JumpOffset = _jumpOffset,
                ShadowScale = shadowScale * _depthScale,
                WalkPhase = _walkPhase,
                BlinkAmount = _blinkAmount,
                LookX = _lookX,
                LookY = _lookY,
                BlushIntensity = _blushIntensity,
                RecallGlow = _recallGlow,
                VelocityX = visualVx,
                BubbleText = _bubbleText,
                BubbleAlpha = bubbleAlpha,
                Particles = _particles,
                UseCustomSkin = _useCustomSkin
            });
        }

        private void UpdateIdle(double dt, Rect work, bool autoWander)
        {
            SettleYawToTarget(dt);
            _tiltDeg += (0.0 - _tiltDeg) * Math.Min(1.0, dt * 8.0);
            _spinVelocity *= Math.Max(0.0, 1.0 - dt * 6.0);

            if (FootY < work.Bottom - 1.0)
            {
                State = PetBehaviorState.Falling;
                return;
            }

            if (!autoWander) return;

            _stateTimer -= dt;
            if (_stateTimer <= 0.0)
            {
                double roll = _rng.NextDouble();
                if (roll < 0.44)
                {
                    State = PetBehaviorState.Walk;
                    _walkDir = _rng.Next(2) == 0 ? 1 : -1;
                    if (FootX < work.Left + 140) _walkDir = 1;
                    if (FootX > work.Right - 140) _walkDir = -1;
                    // Turn toward walking direction (shows cute 3/4 side snout!)
                    _targetYaw = _walkDir * 0.72;
                    _stateTimer = 2.0 + _rng.NextDouble() * 3.4;
                }
                else if (roll < 0.74)
                {
                    // Spontaneous upright Carlton spin!
                    TriggerSpin(false, true);
                }
                else if (roll < 0.87)
                {
                    TriggerSleep(true);
                }
                else
                {
                    // Cute turn-to-side glance or mini hop
                    _scaleX = 1.10;
                    _scaleY = 0.90;
                    _jumpOffset = 11.0;
                    _targetYaw = (_rng.NextDouble() - 0.5) * 1.15;
                    _stateTimer = 2.2 + _rng.NextDouble() * 2.5;
                }
            }
        }

        private void UpdateWalk(double dt, Rect work, bool autoWander)
        {
            if (!autoWander)
            {
                State = PetBehaviorState.Idle;
                return;
            }

            double speed = 54.0 * _scale;
            FootX += _walkDir * speed * dt;
            _walkPhase += dt * 5.2;
            _jumpOffset = Math.Abs(Math.Sin(_walkPhase * 2.2)) * 5.5;
            _tiltDeg = Math.Sin(_walkPhase * 2.2) * 3.8 * _walkDir;
            _targetYaw = _walkDir * 0.75;
            SettleYawToTarget(dt);

            if (FootX < work.Left + 70.0)
            {
                FootX = work.Left + 70.0;
                _walkDir = 1;
            }
            else if (FootX > work.Right - 70.0)
            {
                FootX = work.Right - 70.0;
                _walkDir = -1;
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0.0)
            {
                State = PetBehaviorState.Idle;
                _targetYaw = 0.0;
                _stateTimer = 2.0 + _rng.NextDouble() * 3.5;
            }
        }

        private void UpdateSpin(double dt, Rect work)
        {
            _yaw += _spinVelocity * dt;
            _stateTimer -= dt;

            // Gentle hover/bob above the ground shadow while spinning upright (matches Bilibili video!)
            double absV = Math.Abs(_spinVelocity);
            _jumpOffset = 4.5 + Math.Abs(Math.Sin(_time * (5.2 + _spinCombo * 1.3))) * (6.5 + _spinCombo * 2.0);
            _tiltDeg = Math.Sin(_time * 8.0) * (2.5 + _spinCombo * 1.1);

            if (Math.Abs(Vx) > 2.0)
            {
                FootX += Vx * dt;
                Vx *= Math.Max(0.0, 1.0 - dt * 2.6);
                ClampHorizontalWithBounce(work);
            }

            _spinSparkleTimer -= dt;
            if (_spinSparkleTimer <= 0.0)
            {
                _spinSparkleTimer = Math.Max(0.09, 0.28 - _spinCombo * 0.04);
                SpawnOrbitSparkle();
            }

            if (_stateTimer < 0.75)
            {
                _spinVelocity *= Math.Max(0.0, 1.0 - dt * 2.8);
            }

            if (_stateTimer <= 0.0 || absV < 1.2)
            {
                int endedCombo = _spinCombo;
                _spinVelocity = 0.0;
                _spinCombo = 0;
                NormalizeYaw();

                if (endedCombo >= 3)
                {
                    State = PetBehaviorState.Dizzy;
                    _stateTimer = 2.6;
                    _targetYaw = 0.0;
                    ShowBubble("转晕啦... @_@", 2.2);
                }
                else
                {
                    State = PetBehaviorState.Idle;
                    _targetYaw = 0.0;
                    _scaleX = 1.13;
                    _scaleY = 0.88;
                    _stateTimer = 2.5 + _rng.NextDouble() * 3.0;
                }
            }
        }

        private void UpdateDizzy(double dt, Rect work)
        {
            SettleYawToTarget(dt);
            _tiltDeg = Math.Sin(_time * 7.5) * 10.0;
            _stateTimer -= dt;
            if (_stateTimer <= 0.0)
            {
                State = PetBehaviorState.Idle;
                _scaleX = 0.92;
                _scaleY = 1.10;
                _stateTimer = 2.5 + _rng.NextDouble() * 2.0;
                ShowBubble("缓过来啦~", 1.5);
            }
        }

        private void UpdateDragged(double dt)
        {
            double targetTilt = Math.Max(-26.0, Math.Min(26.0, -_smoothDragVx * 0.042));
            _tiltDeg += (targetTilt - _tiltDeg) * Math.Min(1.0, dt * 12.0);
            _targetYaw = Math.Max(-0.35, Math.Min(0.35, _smoothDragVx * 0.0006));
            SettleYawToTarget(dt);
            _scaleX += (0.93 - _scaleX) * Math.Min(1.0, dt * 8.0);
            _scaleY += (1.08 - _scaleY) * Math.Min(1.0, dt * 8.0);

            // Occasional adorable falling white teardrops while lifted!
            _tearTimer -= dt;
            if (_tearTimer <= 0.0)
            {
                _tearTimer = 0.42;
                double side = _rng.Next(2) == 0 ? -1.0 : 1.0;
                _particles.Add(new PetParticle
                {
                    Kind = ParticleKind.TearDrop,
                    X = 110.0 + side * 14.0,
                    Y = 134.0,
                    Vx = side * (12.0 + _rng.NextDouble() * 14.0),
                    Vy = 48.0 + _rng.NextDouble() * 26.0,
                    Size = 4.2,
                    Life = 0.0,
                    MaxLife = 0.65,
                    Color = Color.FromArgb(230, 255, 255, 255)
                });
            }
        }

        private void UpdatePhysicsAir(double dt, Rect work)
        {
            const double gravity = 1480.0;
            Vy += gravity * dt;
            FootX += Vx * dt;
            FootY += Vy * dt;

            if (Math.Abs(_spinVelocity) > 0.2)
            {
                _yaw += _spinVelocity * dt;
            }
            _tiltDeg = Math.Max(-24.0, Math.Min(24.0, Vx * 0.038));

            if (State == PetBehaviorState.RecallDash)
            {
                _spinSparkleTimer -= dt;
                if (_spinSparkleTimer <= 0.0)
                {
                    _spinSparkleTimer = 0.07;
                    SpawnOrbitSparkle();
                }
            }

            ClampHorizontalWithBounce(work);

            if (FootY < work.Top + 115.0 * _scale)
            {
                FootY = work.Top + 115.0 * _scale;
                if (Vy < 0) Vy = -Vy * 0.5;
            }

            if (FootY >= work.Bottom)
            {
                FootY = work.Bottom;
                double impactSpeed = Math.Abs(Vy);

                double squash = Math.Min(0.26, impactSpeed / 1600.0);
                _scaleX = 1.0 + squash;
                _scaleY = 1.0 - squash * 0.85;
                SpawnLandingDust();

                if (impactSpeed > 260.0)
                {
                    Vy = -impactSpeed * 0.42;
                    Vx *= 0.72;
                    SoundEngine.PlayPop();
                    if (State == PetBehaviorState.RecallDash)
                    {
                        SpawnBurstParticles(ParticleKind.HollowStar, 4, Appearance.SparkleGold);
                    }
                }
                else
                {
                    Vy = 0.0;
                    if (Math.Abs(Vx) > 190.0 || State == PetBehaviorState.RecallDash)
                    {
                        _spinVelocity = (Vx >= 0 ? 1.0 : -1.0) * 13.5;
                        TriggerSpin(false, false);
                        ShowBubble("顺势转起来~♪", 1.7);
                    }
                    else
                    {
                        Vx = 0.0;
                        _spinVelocity = 0.0;
                        NormalizeYaw();
                        _targetYaw = 0.0;
                        State = PetBehaviorState.Idle;
                        _stateTimer = 2.0 + _rng.NextDouble() * 2.5;
                    }
                }
            }
        }

        private void UpdateSleep(double dt, Rect work)
        {
            SettleYawToTarget(dt);
            _tiltDeg = Math.Sin(_time * 1.4) * 2.0;
            _sleepZTimer -= dt;

            if (_sleepZTimer <= 0.0)
            {
                _sleepZTimer = 1.3;
                _particles.Add(new PetParticle
                {
                    Kind = ParticleKind.SleepZ,
                    X = 132.0 + (_rng.NextDouble() - 0.5) * 10.0,
                    Y = 96.0,
                    Vx = 12.0 + _rng.NextDouble() * 8.0,
                    Vy = -26.0 - _rng.NextDouble() * 8.0,
                    Size = 11.0 + _rng.NextDouble() * 4.0,
                    Life = 0.0,
                    MaxLife = 1.9,
                    Color = Color.FromArgb(215, 118, 178, 206)
                });
            }

            if (FootY < work.Bottom - 1.0)
            {
                State = PetBehaviorState.Falling;
                return;
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0.0)
            {
                State = PetBehaviorState.Idle;
                _scaleX = 0.92;
                _scaleY = 1.10;
                _stateTimer = 3.0 + _rng.NextDouble() * 2.5;
            }
        }

        private void UpdateStacked(double dt)
        {
            if (StackedOn == null)
            {
                State = PetBehaviorState.Falling;
                return;
            }

            double wobble = Math.Sin(_time * 4.2 + PetIndex) * 2.4;
            FootX = StackedOn.FootX + wobble;
            FootY = StackedOn.FootY - 76.0 * _scale;
            _tiltDeg = Math.Sin(_time * 4.2 + PetIndex) * 3.2;
            _targetYaw = 0.0;
            SettleYawToTarget(dt);
        }

        private void UpdateOrbitDance(double dt, Rect work)
        {
            // Tight 3D huddle carousel: Carltons chase each other closely in a horizontal ellipse,
            // smoothly passing in front of & behind one another with perspective scaling and tangent yaw!
            _orbitAngle += _orbitAngularSpeed * dt;
            if (!_orbitInfinite)
            {
                _stateTimer -= dt;
            }

            // Tangent-synced 3D facing: shows front face in foreground, 3/4 snout on turns, smooth white back in background!
            // At higher combos (>=3), adds playful extra self-spin on top of the tight orbit.
            if (_spinCombo >= 3)
            {
                _orbitSelfSpinExtra += (5.0 + (_spinCombo - 3) * 4.5) * dt;
            }
            _yaw = -_orbitAngle + 0.52 + _orbitSelfSpinExtra;

            double cosA = Math.Cos(_orbitAngle);
            double sinA = Math.Sin(_orbitAngle); // +1 = foreground, -1 = background
            double targetX = _orbitCenterX + cosA * _orbitRadius;
            double targetY = _orbitCenterY + sinA * (_orbitRadius * 0.36);

            targetX = Math.Max(work.Left + 70.0, Math.Min(work.Right - 70.0, targetX));
            targetY = Math.Max(work.Top + 135.0, Math.Min(work.Bottom, targetY));

            // Snap swiftly into formation when gathering, then hug the tight ellipse smoothly
            double follow = Math.Min(1.0, dt * 11.5);
            FootX += (targetX - FootX) * follow;
            FootY += (targetY - FootY) * follow;

            // Subtle 3D perspective depth: slightly larger in foreground, smaller when passing behind!
            double targetDepth = 1.0 + sinA * 0.068;
            _depthScale += (targetDepth - _depthScale) * Math.Min(1.0, dt * 12.0);

            // Playful hovering bounce above the ground shadow + gentle lean into the turn
            _jumpOffset = 4.5 + Math.Abs(Math.Sin(_orbitAngle * 2.0 + PetIndex * 0.7)) * (6.0 + _spinCombo * 1.4);
            _tiltDeg = cosA * (5.5 + _spinCombo * 1.2);

            _spinSparkleTimer -= dt;
            if (_spinSparkleTimer <= 0.0)
            {
                _spinSparkleTimer = Math.Max(0.11, 0.28 - _spinCombo * 0.04);
                SpawnOrbitSparkle();
            }

            if (!_orbitInfinite && _stateTimer <= 0.0)
            {
                int endedCombo = _spinCombo;
                _spinVelocity = 0.0;
                _spinCombo = 0;
                _orbitSelfSpinExtra = 0.0;
                NormalizeYaw();
                _targetYaw = 0.0;

                if (endedCombo >= 3)
                {
                    State = PetBehaviorState.Dizzy;
                    _stateTimer = 2.4;
                    ShowBubble("转晕啦... @_@", 2.0);
                }
                else
                {
                    State = PetBehaviorState.Falling;
                    Vy = -45.0;
                    Vx = 0.0;
                }
            }
        }

        private void UpdateGreet(double dt)
        {
            SettleYawToTarget(dt);
            _tiltDeg = Math.Sin(_time * 11.0) * 4.5;
            _stateTimer -= dt;
            if (_stateTimer <= 0.0)
            {
                State = PetBehaviorState.Idle;
                _targetYaw = 0.0;
                _stateTimer = 2.0 + _rng.NextDouble() * 2.0;
            }
        }

        private void UpdateBlink(double dt)
        {
            _blinkTimer -= dt;
            if (_blinkTimer <= 0.0)
            {
                double progress = -_blinkTimer / 0.16;
                if (progress >= 1.0)
                {
                    _blinkAmount = 0.0;
                    _blinkTimer = 2.2 + _rng.NextDouble() * 3.8;
                }
                else
                {
                    _blinkAmount = Math.Sin(progress * Math.PI);
                }
            }
            else
            {
                _blinkAmount = 0.0;
            }
        }

        private void UpdateEyeGaze(double dt)
        {
            if (State == PetBehaviorState.Sleep || State == PetBehaviorState.Spin || State == PetBehaviorState.Dizzy)
            {
                _lookX *= 0.85;
                _lookY *= 0.85;
                return;
            }

            Point cursor = GetCursorDipPosition();
            double dx = cursor.X - FootX;
            double dy = cursor.Y - (FootY - 64.0 * _scale);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double targetX = 0.0;
            double targetY = 0.0;
            if (dist > 10.0 && dist < 380.0)
            {
                double strength = 1.0 - dist / 380.0;
                targetX = (dx / dist) * strength;
                targetY = (dy / dist) * strength;
            }
            _lookX += (targetX - _lookX) * Math.Min(1.0, dt * 8.0);
            _lookY += (targetY - _lookY) * Math.Min(1.0, dt * 8.0);
        }

        private void UpdateParticles(double dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    _particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Rotation += p.RotationSpeed * dt;
                if (p.Kind == ParticleKind.HollowStar || p.Kind == ParticleKind.DustPuff || p.Kind == ParticleKind.PlusSparkle)
                {
                    p.Vx *= Math.Max(0.0, 1.0 - dt * 2.2);
                    p.Vy *= Math.Max(0.0, 1.0 - dt * 1.6);
                }
                else if (p.Kind == ParticleKind.TearDrop)
                {
                    p.Vy += 260.0 * dt;
                }
            }
        }

        private void SpawnBurstParticles(ParticleKind kind, int count, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                double ang = _rng.NextDouble() * Math.PI * 2.0;
                double spd = 38.0 + _rng.NextDouble() * 68.0;
                _particles.Add(new PetParticle
                {
                    Kind = kind,
                    X = 110.0 + (_rng.NextDouble() - 0.5) * 32.0,
                    Y = 132.0 + (_rng.NextDouble() - 0.5) * 28.0,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - 32.0,
                    Size = 5.5 + _rng.NextDouble() * 4.5,
                    Life = 0.0,
                    MaxLife = 0.65 + _rng.NextDouble() * 0.45,
                    Rotation = _rng.NextDouble() * Math.PI,
                    RotationSpeed = (_rng.NextDouble() - 0.5) * 6.0,
                    Color = Color.FromArgb(240, color.R, color.G, color.B)
                });
            }
        }

        private void SpawnPlusSparkles(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _particles.Add(new PetParticle
                {
                    Kind = ParticleKind.PlusSparkle,
                    X = 110.0 + (_rng.NextDouble() - 0.5) * 76.0,
                    Y = 130.0 + (_rng.NextDouble() - 0.5) * 62.0,
                    Vx = (_rng.NextDouble() - 0.5) * 22.0,
                    Vy = -18.0 - _rng.NextDouble() * 24.0,
                    Size = 3.2 + _rng.NextDouble() * 2.4,
                    Life = 0.0,
                    MaxLife = 0.55 + _rng.NextDouble() * 0.4,
                    Color = Color.FromArgb(235, 255, 255, 255)
                });
            }
        }

        private void SpawnOrbitSparkle()
        {
            double ang = _rng.NextDouble() * Math.PI * 2.0;
            bool isStar = _rng.Next(2) == 0;
            Color col = isStar ? Appearance.SparkleGold : Appearance.TrailCyan;
            _particles.Add(new PetParticle
            {
                Kind = isStar ? ParticleKind.HollowStar : ParticleKind.PlusSparkle,
                X = 110.0 + Math.Cos(ang) * 44.0,
                Y = 138.0 + Math.Sin(ang) * 26.0,
                Vx = -Math.Sin(ang) * 28.0,
                Vy = -22.0 - _rng.NextDouble() * 18.0,
                Size = isStar ? (5.2 + _rng.NextDouble() * 3.5) : (3.4 + _rng.NextDouble() * 1.8),
                Life = 0.0,
                MaxLife = 0.60 + _rng.NextDouble() * 0.35,
                Rotation = _rng.NextDouble() * Math.PI,
                RotationSpeed = 4.5,
                Color = Color.FromArgb(235, col.R, col.G, col.B)
            });
        }

        private void SpawnRippleRing()
        {
            _particles.Add(new PetParticle
            {
                Kind = ParticleKind.RippleRing,
                X = 110.0,
                Y = 184.0,
                Vx = 0,
                Vy = 0,
                Size = 44.0,
                Life = 0.0,
                MaxLife = 0.65,
                Color = Color.FromArgb(225, 255, 255, 255)
            });
        }

        private void SpawnLandingDust()
        {
            for (int i = 0; i < 4; i++)
            {
                double dir = (i % 2 == 0) ? -1.0 : 1.0;
                _particles.Add(new PetParticle
                {
                    Kind = ParticleKind.DustPuff,
                    X = 110.0 + dir * (14.0 + _rng.NextDouble() * 10.0),
                    Y = 184.0,
                    Vx = dir * (28.0 + _rng.NextDouble() * 24.0),
                    Vy = -8.0 - _rng.NextDouble() * 10.0,
                    Size = 6.0 + _rng.NextDouble() * 3.0,
                    Life = 0.0,
                    MaxLife = 0.38,
                    Color = Color.FromArgb(140, 215, 228, 236)
                });
            }
        }

        private void ClampHorizontalWithBounce(Rect work)
        {
            if (FootX < work.Left + 62.0 * _scale)
            {
                FootX = work.Left + 62.0 * _scale;
                if (Vx < 0) Vx = -Vx * 0.65;
            }
            else if (FootX > work.Right - 62.0 * _scale)
            {
                FootX = work.Right - 62.0 * _scale;
                if (Vx > 0) Vx = -Vx * 0.65;
            }
        }

        private void NormalizeYaw()
        {
            _yaw = _yaw % (Math.PI * 2.0);
            if (_yaw > Math.PI) _yaw -= Math.PI * 2.0;
            if (_yaw < -Math.PI) _yaw += Math.PI * 2.0;
        }

        private void SettleYawToTarget(double dt)
        {
            NormalizeYaw();
            double diff = _targetYaw - _yaw;
            if (diff > Math.PI) diff -= Math.PI * 2.0;
            if (diff < -Math.PI) diff += Math.PI * 2.0;
            _yaw += diff * Math.Min(1.0, dt * 7.5);
        }

        private Point GetCursorDipPosition()
        {
            POINT pt;
            GetCursorPos(out pt);
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
            }
            return new Point(pt.X, pt.Y);
        }

        private void OnMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            _pointerDown = true;
            _isDragging = false;
            _dragStartCursor = GetCursorDipPosition();
            _lastDragCursor = _dragStartCursor;
            _lastDragTime = DateTime.UtcNow;
            _dragAnchorOffsetX = FootX - _dragStartCursor.X;
            _dragAnchorOffsetY = FootY - _dragStartCursor.Y;
            _smoothDragVx = 0.0;
            _smoothDragVy = 0.0;
            CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_pointerDown || e.LeftButton != MouseButtonState.Pressed) return;

            Point cur = GetCursorDipPosition();
            if (!_isDragging)
            {
                double dx = cur.X - _dragStartCursor.X;
                double dy = cur.Y - _dragStartCursor.Y;
                if (dx * dx + dy * dy >= 36.0)
                {
                    _isDragging = true;
                    UnstackSelf();
                    State = PetBehaviorState.Dragged;
                    _spinVelocity = 0.0;
                    _spinCombo = 0;
                    _tearTimer = 0.15;
                    ShowBubble(Pick("呜呜放我下来...", "委屈巴巴 T_T", "床单要掉啦..."), 1.8);
                }
                else
                {
                    return;
                }
            }

            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastDragTime).TotalSeconds;
            if (dt > 0.002)
            {
                double instVx = (cur.X - _lastDragCursor.X) / dt;
                double instVy = (cur.Y - _lastDragCursor.Y) / dt;
                _smoothDragVx = _smoothDragVx * 0.65 + instVx * 0.35;
                _smoothDragVy = _smoothDragVy * 0.65 + instVy * 0.35;
                _lastDragCursor = cur;
                _lastDragTime = now;
            }

            FootX = cur.X + _dragAnchorOffsetX;
            FootY = cur.Y + _dragAnchorOffsetY;
            SyncWindowPosition();
        }

        private void OnMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pointerDown) return;
            _pointerDown = false;
            ReleaseMouseCapture();

            if (_isDragging)
            {
                _isDragging = false;
                if (_manager.TryStackOnNearby(this))
                {
                    return;
                }

                Vx = Math.Max(-1100.0, Math.Min(1100.0, _smoothDragVx));
                Vy = Math.Max(-950.0, Math.Min(950.0, _smoothDragVy));
                State = PetBehaviorState.Falling;
                if (Math.Abs(Vx) > 240.0)
                {
                    _spinVelocity = Math.Sign(Vx) * 12.0;
                }
            }
            else
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    _manager.TriggerHuddleSpinAround(this, true);
                }
                else if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                {
                    TriggerRecallDash();
                }
                else
                {
                    // If 2~3 Carltons are active, clicking naturally gathers them into the iconic tight huddle spin!
                    // (Single Carlton still spins in place as before.)
                    _manager.HandlePetClicked(this);
                }
            }
            e.Handled = true;
        }

        private void OnAnyMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                TriggerRecallDash();
                e.Handled = true;
            }
        }

        private void OnMouseRightUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = _manager.BuildWpfContextMenu(this);
            menu.PlacementTarget = this;
            menu.IsOpen = true;
            e.Handled = true;
        }

        private string Pick(params string[] items)
        {
            return items[_rng.Next(items.Length)];
        }
    }
}
