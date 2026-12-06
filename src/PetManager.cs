using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CarltonDesktopPet
{
    public class PetManager : IDisposable
    {
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        public AppConfig Config { get; private set; }

        private readonly List<PetWindow> _pets = new List<PetWindow>();
        private readonly DispatcherTimer _timer;
        private readonly Random _rng = new Random();
        private readonly string _baseDir;
        private readonly string _configPath;
        private readonly string _skinsDir;

        private CustomSkinFrames _customSkin;
        private bool _useCustomSkin;
        private Forms.NotifyIcon _trayIcon;
        private DateTime _lastTick;
        private double _socialCooldown = 5.0;
        private string _lastZOrderKey = string.Empty;
        private bool _disposed;

        public PetManager()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_baseDir, "carlton-settings.ini");
            _skinsDir = Path.Combine(_baseDir, "skins");

            Config = LoadConfig();
            SoundEngine.Enabled = Config.SoundEnabled;
            SoundEngine.Initialize();

            ReloadCustomSkin(false);
            SetupTrayIcon();

            SetPetCount(Config.PetCount, true);

            if (_pets.Count >= 2 && Config.ContinuousHuddleSpin)
            {
                TriggerHuddleSpinAround(_pets[0], true);
            }

            _lastTick = DateTime.UtcNow;
            _timer = new DispatcherTimer(DispatcherPriority.Render);
            _timer.Interval = TimeSpan.FromMilliseconds(16); // ~60 FPS
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastTick).TotalSeconds;
            _lastTick = now;
            if (dt <= 0.0) dt = 0.016;
            if (dt > 0.06) dt = 0.06;

            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].Tick(dt, Config.AutoWander);
            }

            if (_pets.Count >= 2)
            {
                SyncDepthZOrder();
                if (Config.AutoWander && !Config.ContinuousHuddleSpin)
                {
                    CheckSocialInteractions(dt);
                }
            }
        }

        /// <summary>
        /// Dynamically sorts multi-pet WPF windows front-to-back by FootY so foreground Carltons
        /// cleanly glide in front of background Carltons during tight 3D huddle orbits!
        /// </summary>
        private void SyncDepthZOrder()
        {
            var ordered = new List<PetWindow>(_pets);
            // Largest FootY = closest to foreground (frontmost); stacked upper pets draw in front of their base
            ordered.Sort((a, b) =>
            {
                if (a.StackedOn == b) return -1;
                if (b.StackedOn == a) return 1;
                int cmp = b.FootY.CompareTo(a.FootY);
                return cmp != 0 ? cmp : a.PetIndex.CompareTo(b.PetIndex);
            });

            string key = string.Empty;
            for (int i = 0; i < ordered.Count; i++)
            {
                key += ordered[i].PetIndex.ToString();
            }
            if (key == _lastZOrderKey) return;
            _lastZOrderKey = key;

            try
            {
                IntPtr prevHwnd = IntPtr.Zero;
                for (int i = 0; i < ordered.Count; i++)
                {
                    IntPtr hwnd = new WindowInteropHelper(ordered[i]).Handle;
                    if (hwnd == IntPtr.Zero) continue;

                    if (i == 0)
                    {
                        if (Config.Topmost)
                        {
                            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                        }
                    }
                    else if (prevHwnd != IntPtr.Zero)
                    {
                        // Place ordered[i] immediately BEHIND ordered[i - 1]
                        SetWindowPos(hwnd, prevHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                    prevHwnd = hwnd;
                }
            }
            catch
            {
                // Ignore transient window handle states during close
            }
        }

        private void CheckSocialInteractions(double dt)
        {
            _socialCooldown -= dt;
            if (_socialCooldown > 0.0) return;

            for (int i = 0; i < _pets.Count; i++)
            {
                for (int j = i + 1; j < _pets.Count; j++)
                {
                    var a = _pets[i];
                    var b = _pets[j];
                    if ((a.State != PetBehaviorState.Walk && a.State != PetBehaviorState.Idle) ||
                        (b.State != PetBehaviorState.Walk && b.State != PetBehaviorState.Idle))
                    {
                        continue;
                    }

                    double dx = b.FootX - a.FootX;
                    double dy = b.FootY - a.FootY;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < 105.0 * Config.Scale)
                    {
                        _socialCooldown = 14.0 + _rng.NextDouble() * 10.0;
                        if (_rng.NextDouble() < 0.65)
                        {
                            // Gather all idle/walking pets into a cozy tight 3D huddle circle!
                            TriggerHuddleSpinAround(a, false);
                        }
                        else
                        {
                            a.TriggerGreet(dx);
                            b.TriggerGreet(-dx);
                        }
                        return;
                    }
                }
            }
        }

        public void HandlePetClicked(PetWindow clickedPet)
        {
            if (_pets.Count <= 1)
            {
                clickedPet.TriggerSpin(true);
                return;
            }

            // If already huddling in orbit, clicking boosts the entire cluster's speed & excitement!
            if (clickedPet.State == PetBehaviorState.OrbitDance)
            {
                int nextCombo = Math.Min(4, clickedPet.CurrentSpinCombo + 1);
                SoundEngine.PlaySpin(nextCombo >= 3);
                for (int i = 0; i < _pets.Count; i++)
                {
                    if (_pets[i].State == PetBehaviorState.OrbitDance)
                    {
                        _pets[i].BoostOrbitDance(nextCombo, 8.5);
                    }
                }
                return;
            }

            // Otherwise immediately huddle all 2~3 Carltons right around the clicked spot and circle!
            TriggerHuddleSpinAround(clickedPet, Config.ContinuousHuddleSpin);
        }

        public double GetTightHuddleRadius()
        {
            // Tight overlapping 3D merry-go-round radius matching Bilibili in-game tile pairs/trios!
            return (_pets.Count == 2 ? 35.0 : 47.0) * Config.Scale;
        }

        public void TriggerHuddleSpinAround(PetWindow anchor, bool infinite)
        {
            if (_pets.Count == 1)
            {
                _pets[0].TriggerSpin(true);
                return;
            }

            Rect work = SystemParameters.WorkArea;
            double centerX = anchor != null ? anchor.FootX : work.Right - 220.0;
            centerX = Math.Max(work.Left + 130.0, Math.Min(work.Right - 130.0, centerX));
            double centerY = work.Bottom - 18.0 * Config.Scale;
            double radius = GetTightHuddleRadius();

            SoundEngine.PlaySpin(false);
            double duration = infinite ? 999999.0 : 8.5;
            for (int i = 0; i < _pets.Count; i++)
            {
                double ang = i * (Math.PI * 2.0 / _pets.Count);
                _pets[i].StartOrbitDance(centerX, centerY, ang, radius, duration, infinite, 1);
            }
            _lastZOrderKey = string.Empty;
        }

        public void SetPetCount(int count, bool initial = false)
        {
            if (count < 1) count = 1;
            if (count > 3) count = 3;
            Config.PetCount = count;

            bool grew = _pets.Count < count;
            while (_pets.Count < count)
            {
                int idx = _pets.Count;
                var appearance = PetAppearance.Create(idx, Config.StyleMode);
                var pet = new PetWindow(this, idx, appearance, Config.Scale, Config.Topmost, _customSkin);
                pet.SetCustomSkin(_customSkin, _useCustomSkin);
                pet.Show();
                _pets.Add(pet);

                if (initial && count == 1)
                {
                    pet.ShowBubble("卡尔顿报到~点我转圈圈！", 3.0);
                }
            }

            while (_pets.Count > count)
            {
                var last = _pets[_pets.Count - 1];
                last.UnstackSelf();
                _pets.RemoveAt(_pets.Count - 1);
                last.Close();
            }

            // Whenever 2 or 3 Carltons are spawned/switched in, immediately greet with the iconic tight huddle spin!
            if (_pets.Count >= 2 && (grew || initial))
            {
                TriggerHuddleSpinAround(_pets[0], Config.ContinuousHuddleSpin);
            }

            _lastZOrderKey = string.Empty;
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetContinuousHuddleSpin(bool enabled)
        {
            Config.ContinuousHuddleSpin = enabled;
            if (enabled)
            {
                if (_pets.Count < 2)
                {
                    SetPetCount(2);
                }
                else
                {
                    TriggerHuddleSpinAround(_pets[0], true);
                }
            }
            else
            {
                WakeAndScatterAll();
            }
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetStyleMode(PetStyleMode mode)
        {
            Config.StyleMode = mode;
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].SetAppearance(PetAppearance.Create(i, mode));
            }
            if (_pets.Count >= 2)
            {
                TriggerHuddleSpinAround(_pets[0], Config.ContinuousHuddleSpin);
            }
            else if (_pets.Count == 1)
            {
                _pets[0].TriggerSpin(false, true);
            }
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetScale(double scale)
        {
            Config.Scale = scale;
            double radius = GetTightHuddleRadius();
            Rect work = SystemParameters.WorkArea;
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].ApplyScale(scale);
                if (_pets[i].State == PetBehaviorState.OrbitDance)
                {
                    _pets[i].UpdateOrbitCenter(_pets[0].FootX, work.Bottom - 18.0 * scale, radius, Config.ContinuousHuddleSpin);
                }
            }
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetTopmost(bool topmost)
        {
            Config.Topmost = topmost;
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].Topmost = topmost;
            }
            _lastZOrderKey = string.Empty;
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetAutoWander(bool enabled)
        {
            Config.AutoWander = enabled;
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetSoundEnabled(bool enabled)
        {
            Config.SoundEnabled = enabled;
            SoundEngine.Enabled = enabled;
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SetShowBubbles(bool enabled)
        {
            Config.ShowBubbles = enabled;
            SaveConfig();
            RefreshTrayMenu();
        }

        public void SpinAllPets()
        {
            if (_pets.Count >= 2)
            {
                TriggerHuddleSpinAround(_pets[0], Config.ContinuousHuddleSpin);
                return;
            }
            SoundEngine.PlaySpin(false);
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].TriggerSpin(true, true);
            }
        }

        public void SpinEachInPlace()
        {
            SoundEngine.PlaySpin(false);
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].TriggerSpin(true, true);
            }
        }

        public void TriggerOrbitDanceAll()
        {
            if (_pets.Count == 1)
            {
                _pets[0].TriggerRecallDash();
                return;
            }
            TriggerHuddleSpinAround(_pets[0], Config.ContinuousHuddleSpin);
        }

        public void StackAllPets()
        {
            if (_pets.Count < 2)
            {
                _pets[0].TriggerRecallDash();
                _pets[0].ShowBubble("召唤2~3只就能叠叠乐啦~", 2.2);
                return;
            }

            Config.ContinuousHuddleSpin = false;
            Rect work = SystemParameters.WorkArea;
            var basePet = _pets[0];
            basePet.WakeUp(false);
            basePet.SetFootPosition(
                Math.Max(work.Left + 110.0, Math.Min(work.Right - 110.0, basePet.FootX)),
                work.Bottom);

            for (int i = 1; i < _pets.Count; i++)
            {
                _pets[i].AttachToStack(basePet);
            }
            _lastZOrderKey = string.Empty;
            RefreshTrayMenu();
        }

        public void SleepAllPets()
        {
            Config.ContinuousHuddleSpin = false;
            SoundEngine.PlaySleep();
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].TriggerSleep(true);
            }
            RefreshTrayMenu();
        }

        public void WakeAndScatterAll()
        {
            Config.ContinuousHuddleSpin = false;
            SoundEngine.PlayPop();
            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].WakeUp(true);
            }
            RefreshTrayMenu();
        }

        public bool TryStackOnNearby(PetWindow dropped)
        {
            if (_pets.Count < 2) return false;

            PetWindow best = null;
            double bestDist = double.MaxValue;

            for (int i = 0; i < _pets.Count; i++)
            {
                var other = _pets[i];
                if (other == dropped) continue;
                if (other.State == PetBehaviorState.Dragged || other.State == PetBehaviorState.OrbitDance) continue;

                double dx = Math.Abs(dropped.FootX - other.FootX);
                double dy = other.FootY - dropped.FootY;
                if (dx < 68.0 * Config.Scale && dy > -35.0 * Config.Scale && dy < 150.0 * Config.Scale)
                {
                    if (dx < bestDist)
                    {
                        bestDist = dx;
                        best = other;
                    }
                }
            }

            if (best != null)
            {
                dropped.AttachToStack(best);
                _lastZOrderKey = string.Empty;
                return true;
            }
            return false;
        }

        public void ReloadCustomSkin(bool notify)
        {
            _customSkin = CustomSkinFrames.LoadFromFolder(_skinsDir);
            if (!_customSkin.HasAny)
            {
                _useCustomSkin = false;
            }
            else if (notify)
            {
                _useCustomSkin = true;
            }

            for (int i = 0; i < _pets.Count; i++)
            {
                _pets[i].SetCustomSkin(_customSkin, _useCustomSkin);
            }
            RefreshTrayMenu();

            if (notify && _pets.Count > 0)
            {
                _pets[0].ShowBubble(_customSkin.HasAny ? "自定义皮肤已加载✦" : "skins文件夹里还没有图片哦", 2.5);
            }
        }

        public void OpenSkinsFolder()
        {
            try
            {
                Directory.CreateDirectory(_skinsDir);
                string readmePath = Path.Combine(_skinsDir, "使用说明.txt");
                if (!File.Exists(readmePath))
                {
                    File.WriteAllText(readmePath,
                        "将自定义卡尔顿图片或动图放入此文件夹，然后在桌宠右键菜单点击「重新加载自定义皮肤」即可启用：\r\n" +
                        "- idle.gif 或 idle.png : 常态形象\r\n" +
                        "- spin.gif 或 spin.png : 转圈圈形象\r\n" +
                        "删除图片或关闭「使用自定义皮肤」即可恢复内置原版幽灵床单卡尔顿。\r\n");
                }
                Process.Start("explorer.exe", _skinsDir);
            }
            catch
            {
                // Ignore explorer launch issues
            }
        }

        public ContextMenu BuildWpfContextMenu(PetWindow clickedPet)
        {
            var menu = new ContextMenu();

            if (_pets.Count >= 2)
            {
                AddWpfItem(menu, "聚拢围在一起转圈圈！(或左键连点)", () => TriggerHuddleSpinAround(clickedPet, Config.ContinuousHuddleSpin));
                AddWpfCheckItem(menu, "持续围在一起转（不自动停）", Config.ContinuousHuddleSpin, () => SetContinuousHuddleSpin(!Config.ContinuousHuddleSpin));
                AddWpfItem(menu, "各自原地立式转圈", () => SpinEachInPlace());
                AddWpfItem(menu, "卡尔顿叠叠乐", () => StackAllPets());
            }
            else
            {
                AddWpfItem(menu, "立式转圈圈！(或直接左键连点)", () => clickedPet.TriggerSpin(true));
                AddWpfItem(menu, "莫菲丝召回冲刺！(中键/Shift+点)", () => clickedPet.TriggerRecallDash());
                AddWpfItem(menu, "召唤3只一起围圈转！", () => SetPetCount(3));
            }
            AddWpfItem(menu, "哄睡模式（全体打盹）", () => SleepAllPets());
            AddWpfItem(menu, "散开自由活动", () => WakeAndScatterAll());

            menu.Items.Add(new Separator());

            var countMenu = new MenuItem { Header = "卡尔顿数量 (" + Config.PetCount + "只)" };
            AddWpfCheckItem(countMenu, "1 只卡尔顿", Config.PetCount == 1, () => SetPetCount(1));
            AddWpfCheckItem(countMenu, "2 只卡尔顿（双宠绕圈）", Config.PetCount == 2, () => SetPetCount(2));
            AddWpfCheckItem(countMenu, "3 只卡尔顿（三宠围圈）", Config.PetCount == 3, () => SetPetCount(3));
            menu.Items.Add(countMenu);

            var styleMenu = new MenuItem { Header = "外观风格" };
            AddWpfCheckItem(styleMenu, "经典原版纯白卡尔顿（全员豆豆眼）", Config.StyleMode == PetStyleMode.ClassicGhost, () => SetStyleMode(PetStyleMode.ClassicGhost));
            AddWpfCheckItem(styleMenu, "三表情差分（豆豆眼 / 委屈哭哭 / 淡定狗）", Config.StyleMode == PetStyleMode.ExpressiveTrio, () => SetStyleMode(PetStyleMode.ExpressiveTrio));
            AddWpfCheckItem(styleMenu, "含沃尔夫彩蛋（第3只深黑三眼床单）", Config.StyleMode == PetStyleMode.IncludeWolf, () => SetStyleMode(PetStyleMode.IncludeWolf));
            menu.Items.Add(styleMenu);

            var sizeMenu = new MenuItem { Header = "宠物大小" };
            AddWpfCheckItem(sizeMenu, "小巧 (80%)", Math.Abs(Config.Scale - 0.8) < 0.05, () => SetScale(0.8));
            AddWpfCheckItem(sizeMenu, "标准 (100%)", Math.Abs(Config.Scale - 1.0) < 0.05, () => SetScale(1.0));
            AddWpfCheckItem(sizeMenu, "大号 (125%)", Math.Abs(Config.Scale - 1.25) < 0.05, () => SetScale(1.25));
            menu.Items.Add(sizeMenu);

            menu.Items.Add(new Separator());

            AddWpfCheckItem(menu, "始终置顶", Config.Topmost, () => SetTopmost(!Config.Topmost));
            AddWpfCheckItem(menu, "自由漫步与随机互动", Config.AutoWander, () => SetAutoWander(!Config.AutoWander));
            AddWpfCheckItem(menu, "显示台词气泡", Config.ShowBubbles, () => SetShowBubbles(!Config.ShowBubbles));
            AddWpfCheckItem(menu, "柔和音效", Config.SoundEnabled, () => SetSoundEnabled(!Config.SoundEnabled));

            var skinMenu = new MenuItem { Header = "自定义皮肤 (PNG/GIF)" };
            AddWpfItem(skinMenu, "打开 skins 文件夹...", () => OpenSkinsFolder());
            AddWpfItem(skinMenu, "重新加载自定义皮肤", () => ReloadCustomSkin(true));
            if (_customSkin != null && _customSkin.HasAny)
            {
                AddWpfCheckItem(skinMenu, "使用自定义皮肤", _useCustomSkin, () =>
                {
                    _useCustomSkin = !_useCustomSkin;
                    for (int i = 0; i < _pets.Count; i++) _pets[i].SetCustomSkin(_customSkin, _useCustomSkin);
                });
            }
            menu.Items.Add(skinMenu);

            menu.Items.Add(new Separator());
            AddWpfItem(menu, "退出卡尔顿桌宠", () => ShutdownApp());

            return menu;
        }

        private static void AddWpfItem(ItemsControl parent, string header, Action onClick)
        {
            var item = new MenuItem { Header = header };
            item.Click += (s, e) => onClick();
            parent.Items.Add(item);
        }

        private static void AddWpfCheckItem(ItemsControl parent, string header, bool isChecked, Action onClick)
        {
            var item = new MenuItem { Header = header, IsChecked = isChecked };
            item.Click += (s, e) => onClick();
            parent.Items.Add(item);
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = CreateCarltonTrayIcon(),
                Text = "卡尔顿桌面宠物 - 双击托盘立刻围在一起转圈圈！",
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => Application.Current.Dispatcher.Invoke(new Action(SpinAllPets));
            RefreshTrayMenu();
        }

        private void RefreshTrayMenu()
        {
            if (_trayIcon == null) return;

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("聚拢围在一起转圈圈！", null, (s, e) => RunUi(SpinAllPets));
            AddTrayCheck(menu, "持续围在一起转（一直转）", Config.ContinuousHuddleSpin, () => SetContinuousHuddleSpin(!Config.ContinuousHuddleSpin));
            menu.Items.Add("卡尔顿叠叠乐", null, (s, e) => RunUi(StackAllPets));
            menu.Items.Add("哄睡模式（打盹）", null, (s, e) => RunUi(SleepAllPets));
            menu.Items.Add("散开自由活动", null, (s, e) => RunUi(WakeAndScatterAll));
            menu.Items.Add(new Forms.ToolStripSeparator());

            var countSub = new Forms.ToolStripMenuItem("卡尔顿数量 (" + Config.PetCount + "只)");
            AddTrayCheck(countSub, "1 只卡尔顿", Config.PetCount == 1, () => SetPetCount(1));
            AddTrayCheck(countSub, "2 只卡尔顿（双宠绕圈）", Config.PetCount == 2, () => SetPetCount(2));
            AddTrayCheck(countSub, "3 只卡尔顿（三宠围圈）", Config.PetCount == 3, () => SetPetCount(3));
            menu.Items.Add(countSub);

            var styleSub = new Forms.ToolStripMenuItem("外观风格");
            AddTrayCheck(styleSub, "经典原版纯白卡尔顿", Config.StyleMode == PetStyleMode.ClassicGhost, () => SetStyleMode(PetStyleMode.ClassicGhost));
            AddTrayCheck(styleSub, "三表情差分（豆豆眼/哭哭/淡定）", Config.StyleMode == PetStyleMode.ExpressiveTrio, () => SetStyleMode(PetStyleMode.ExpressiveTrio));
            AddTrayCheck(styleSub, "含沃尔夫彩蛋（第3只黑床单）", Config.StyleMode == PetStyleMode.IncludeWolf, () => SetStyleMode(PetStyleMode.IncludeWolf));
            menu.Items.Add(styleSub);

            var sizeSub = new Forms.ToolStripMenuItem("宠物大小");
            AddTrayCheck(sizeSub, "小巧 (80%)", Math.Abs(Config.Scale - 0.8) < 0.05, () => SetScale(0.8));
            AddTrayCheck(sizeSub, "标准 (100%)", Math.Abs(Config.Scale - 1.0) < 0.05, () => SetScale(1.0));
            AddTrayCheck(sizeSub, "大号 (125%)", Math.Abs(Config.Scale - 1.25) < 0.05, () => SetScale(1.25));
            menu.Items.Add(sizeSub);

            menu.Items.Add(new Forms.ToolStripSeparator());
            AddTrayCheck(menu, "始终置顶", Config.Topmost, () => SetTopmost(!Config.Topmost));
            AddTrayCheck(menu, "自由漫步", Config.AutoWander, () => SetAutoWander(!Config.AutoWander));
            AddTrayCheck(menu, "柔和音效", Config.SoundEnabled, () => SetSoundEnabled(!Config.SoundEnabled));
            menu.Items.Add("打开 skins 自定义皮肤目录", null, (s, e) => RunUi(OpenSkinsFolder));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => RunUi(ShutdownApp));

            _trayIcon.ContextMenuStrip = menu;
        }

        private void AddTrayCheck(Forms.ToolStripDropDownItem parent, string text, bool check, Action action)
        {
            var item = new Forms.ToolStripMenuItem(text) { Checked = check };
            item.Click += (s, e) => RunUi(action);
            parent.DropDownItems.Add(item);
        }

        private void AddTrayCheck(Forms.ContextMenuStrip parent, string text, bool check, Action action)
        {
            var item = new Forms.ToolStripMenuItem(text) { Checked = check };
            item.Click += (s, e) => RunUi(action);
            parent.Items.Add(item);
        }

        private static void RunUi(Action action)
        {
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(action);
            }
        }

        private static Icon CreateCarltonTrayIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                using (var white = new SolidBrush(System.Drawing.Color.FromArgb(248, 250, 252)))
                using (var dark = new SolidBrush(System.Drawing.Color.FromArgb(46, 48, 60)))
                using (var outline = new Pen(System.Drawing.Color.FromArgb(64, 70, 78), 1.8f))
                using (var stitch = new Pen(System.Drawing.Color.FromArgb(124, 134, 142), 1.2f))
                {
                    g.FillPolygon(dark, new[] { new PointF(9, 25), new PointF(12, 30), new PointF(15, 25) });
                    g.FillPolygon(dark, new[] { new PointF(17, 25), new PointF(20, 30), new PointF(23, 25) });

                    var pts = new[]
                    {
                        new PointF(4, 24),
                        new PointF(8, 12),
                        new PointF(11, 3),
                        new PointF(15, 9),
                        new PointF(17, 9),
                        new PointF(21, 3),
                        new PointF(24, 12),
                        new PointF(28, 24),
                        new PointF(22, 26),
                        new PointF(16, 25),
                        new PointF(10, 26)
                    };
                    g.FillPolygon(white, pts);
                    g.DrawPolygon(outline, pts);

                    g.DrawLine(stitch, 23, 14, 11, 25);
                    g.FillEllipse(dark, 11.5f, 13.5f, 2.6f, 3.6f);
                    g.FillEllipse(dark, 18.0f, 13.5f, 2.6f, 3.6f);
                    g.FillEllipse(dark, 15.2f, 16.2f, 1.8f, 1.4f);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private AppConfig LoadConfig()
        {
            var cfg = new AppConfig();
            try
            {
                if (!File.Exists(_configPath)) return cfg;
                foreach (string raw in File.ReadAllLines(_configPath))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "PetCount":
                            int c; if (int.TryParse(val, out c)) cfg.PetCount = Math.Max(1, Math.Min(3, c));
                            break;
                        case "Scale":
                            double sc; if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc))
                                cfg.Scale = Math.Max(0.6, Math.Min(1.6, sc));
                            break;
                        case "Topmost":
                            bool tm; if (bool.TryParse(val, out tm)) cfg.Topmost = tm;
                            break;
                        case "AutoWander":
                            bool aw; if (bool.TryParse(val, out aw)) cfg.AutoWander = aw;
                            break;
                        case "ContinuousHuddleSpin":
                            bool ch; if (bool.TryParse(val, out ch)) cfg.ContinuousHuddleSpin = ch;
                            break;
                        case "SoundEnabled":
                            bool se; if (bool.TryParse(val, out se)) cfg.SoundEnabled = se;
                            break;
                        case "ShowBubbles":
                            bool sb; if (bool.TryParse(val, out sb)) cfg.ShowBubbles = sb;
                            break;
                        case "StyleMode":
                            PetStyleMode sm; if (Enum.TryParse(val, out sm)) cfg.StyleMode = sm;
                            break;
                    }
                }
            }
            catch
            {
                // Ignore corrupted config
            }
            return cfg;
        }

        private void SaveConfig()
        {
            try
            {
                var lines = new[]
                {
                    "PetCount=" + Config.PetCount,
                    "Scale=" + Config.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "Topmost=" + Config.Topmost,
                    "AutoWander=" + Config.AutoWander,
                    "ContinuousHuddleSpin=" + Config.ContinuousHuddleSpin,
                    "SoundEnabled=" + Config.SoundEnabled,
                    "ShowBubbles=" + Config.ShowBubbles,
                    "StyleMode=" + Config.StyleMode
                };
                File.WriteAllLines(_configPath, lines);
            }
            catch
            {
                // Ignore read-only folder write failures
            }
        }

        public void ShutdownApp()
        {
            Dispose();
            if (Application.Current != null)
            {
                Application.Current.Shutdown();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            for (int i = _pets.Count - 1; i >= 0; i--)
            {
                try { _pets[i].Close(); } catch { }
            }
            _pets.Clear();
        }
    }
}
