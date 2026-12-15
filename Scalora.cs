using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Scalora")]
[assembly: AssemblyProduct("Scalora")]
[assembly: AssemblyDescription("Lightweight Windows display scale switcher")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Scalora
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = "Local\\Scalora_Tray_SingleInstance";
        private const string ToggleSignalEventName = "Local\\Scalora_Toggle_Signal";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new IntPtr(-4);

        [STAThread]
        private static void Main(string[] args)
        {
            EnableHighDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool trayOnly = (args.Length == 1 && (args[0] == "--tray" || args[0] == "-t"));
            if (args.Length > 0 && !trayOnly)
            {
                RunOneShotCommand(args);
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!trayOnly)
                    {
                        SignalRunningInstance();
                    }
                    return;
                }

                using (EventWaitHandle toggleSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ToggleSignalEventName))
                {
                    Application.Run(new ScaloraTrayContext(toggleSignal, !trayOnly));
                }
            }
        }

        private static void EnableHighDpi()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2))
                {
                    return;
                }
            }
            catch
            {
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        private static void RunOneShotCommand(string[] args)
        {
            try
            {
                ScaleToggleService.Toggle(ParseScaleArgument(args));
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
        }

        private static int ParseScaleArgument(string[] args)
        {
            string raw;
            if (args.Length == 1)
            {
                raw = args[0];
            }
            else if (args.Length == 2 && (args[0] == "--scale" || args[0] == "-s"))
            {
                raw = args[1];
            }
            else
            {
                throw new ArgumentException("用法：Scalora.exe [缩放百分比]\n例如：Scalora.exe 150");
            }

            raw = raw.Trim().TrimEnd('%');
            int value;
            if (!int.TryParse(raw, out value) || !DisplayScaleController.IsKnownScalePercent(value))
            {
                throw new ArgumentException(
                    string.Format("不支持的缩放比例 \"{0}\"。\n可选值：{1}", raw, DisplayScaleController.KnownScalesText));
            }

            return value;
        }

        private static void SignalRunningInstance()
        {
            try
            {
                using (EventWaitHandle toggleSignal = EventWaitHandle.OpenExisting(ToggleSignalEventName))
                {
                    toggleSignal.Set();
                }
            }
            catch
            {
                try
                {
                    ScaleToggleService.Toggle(null);
                }
                catch (Exception ex)
                {
                    ShowError(ex.Message);
                }
            }
        }

        internal static void ShowError(string message)
        {
            MessageBox.Show(message, "Scalora", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal struct ScalePair
    {
        public readonly int DefaultPercent;
        public readonly int TargetPercent;

        public ScalePair(int defaultPercent, int targetPercent)
        {
            DefaultPercent = defaultPercent;
            TargetPercent = targetPercent;
        }
    }

    internal sealed class ScaloraTrayContext : ApplicationContext
    {
        private const uint ImageIcon = 1;
        private const uint LrShared = 0x00008000;
        private const int SmCxSmIcon = 49;
        private const int SmCySmIcon = 50;
        private static readonly IntPtr IdiApplication = new IntPtr(32512);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadImage(IntPtr hInst, IntPtr name, uint type, int cx, int cy, uint fuLoad);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private sealed class SignalWindow : NativeWindow
        {
            private const int WmAppSignal = 0x8001;
            private static readonly IntPtr HwndMessage = new IntPtr(-3);
            private readonly Action _onSignal;

            [DllImport("user32.dll")]
            private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

            public SignalWindow(Action onSignal)
            {
                _onSignal = onSignal;
                CreateHandle(new CreateParams { Parent = HwndMessage });
            }

            public void PostSignal()
            {
                IntPtr hwnd = Handle;
                if (hwnd != IntPtr.Zero)
                {
                    PostMessage(hwnd, WmAppSignal, IntPtr.Zero, IntPtr.Zero);
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WmAppSignal)
                {
                    _onSignal();
                    return;
                }

                base.WndProc(ref m);
            }
        }

        private readonly NotifyIcon _notifyIcon;
        private readonly SignalWindow _signalWindow;
        private readonly RegisteredWaitHandle _signalWait;
        private readonly Icon _appIcon;
        private FluentFlyoutForm _activeFlyout;
        private volatile bool _disposed;

        public ScaloraTrayContext(EventWaitHandle toggleSignal, bool toggleOnStart)
        {
            _signalWindow = new SignalWindow(OnExternalToggle);

            _appIcon = LoadAppIcon();
            _notifyIcon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "Scalora · 左键切换缩放",
                Visible = true
            };
            _notifyIcon.MouseUp += OnTrayMouseUp;

            _signalWait = ThreadPool.RegisterWaitForSingleObject(
                toggleSignal,
                OnSignalWaitCallback,
                null,
                Timeout.Infinite,
                false);

            if (toggleOnStart)
            {
                if (!ExecuteScaleAction(delegate { return ScaleToggleService.Toggle(null); }))
                {
                    RefreshTooltip();
                }
            }
            else
            {
                RefreshTooltip();
            }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                IntPtr hModule = GetModuleHandle(null);
                int cx = GetSystemMetrics(SmCxSmIcon);
                int cy = GetSystemMetrics(SmCySmIcon);
                IntPtr hIcon = LoadImage(hModule, IdiApplication, ImageIcon, cx, cy, LrShared);
                if (hIcon != IntPtr.Zero)
                {
                    return Icon.FromHandle(hIcon);
                }
            }
            catch
            {
            }

            return SystemIcons.Application;
        }

        private void OnSignalWaitCallback(object state, bool timedOut)
        {
            if (!_disposed)
            {
                _signalWindow.PostSignal();
            }
        }

        private void OnExternalToggle()
        {
            if (!_disposed)
            {
                ExecuteScaleAction(delegate { return ScaleToggleService.Toggle(null); });
            }
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                CloseActiveFlyout();
                ExecuteScaleAction(delegate { return ScaleToggleService.Toggle(null); });
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowFlyoutCard();
            }
        }

        private void ShowFlyoutCard()
        {
            if (_activeFlyout != null && !_activeFlyout.IsDisposed)
            {
                CloseActiveFlyout();
                return;
            }

            Point anchor = Cursor.Position;
            AppConfig config = AppConfig.Load();
            DisplayScaleInfo info = null;
            string errorMessage = null;

            try
            {
                info = DisplayScaleController.GetPrimaryDisplayInfo();
                ApplyTooltip(ScaleToggleService.ResolvePair(info, config));
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
            }

            FluentFlyoutForm flyout = new FluentFlyoutForm(
                anchor,
                info,
                config,
                errorMessage,
                OnFlyoutSelectTarget,
                OnFlyoutSelectDefault,
                OnFlyoutToggle,
                OnFlyoutExit);

            flyout.FormClosed += OnFlyoutClosed;
            _activeFlyout = flyout;
            flyout.ShowAtAnchor();
        }

        private void OnFlyoutSelectTarget(int selectedTarget)
        {
            CloseActiveFlyout();
            ExecuteScaleAction(delegate { return ScaleToggleService.SetTargetAndApply(selectedTarget); });
        }

        private AppConfig OnFlyoutSelectDefault(DisplayScaleInfo info, AppConfig currentConfig, int selectedDefault)
        {
            AppConfig nextConfig = currentConfig.Clone();
            try
            {
                ScalePair pair = ScaleToggleService.SetDefaultScale(info, nextConfig, selectedDefault);
                ApplyTooltip(pair);
                return nextConfig;
            }
            catch (Exception ex)
            {
                Program.ShowError(ex.Message);
                return currentConfig;
            }
        }

        private void OnFlyoutToggle()
        {
            CloseActiveFlyout();
            ExecuteScaleAction(delegate { return ScaleToggleService.Toggle(null); });
        }

        private void OnFlyoutExit()
        {
            CloseActiveFlyout();
            ExitThread();
        }

        private void OnFlyoutClosed(object sender, FormClosedEventArgs e)
        {
            FluentFlyoutForm flyout = (FluentFlyoutForm)sender;
            if (_activeFlyout == flyout)
            {
                _activeFlyout = null;
            }
            flyout.Dispose();
        }

        private void CloseActiveFlyout()
        {
            if (_activeFlyout != null && !_activeFlyout.IsDisposed)
            {
                FluentFlyoutForm closing = _activeFlyout;
                _activeFlyout = null;
                closing.Close();
            }
        }

        private bool ExecuteScaleAction(Func<ScalePair> action)
        {
            try
            {
                ApplyTooltip(action());
                return true;
            }
            catch (Exception ex)
            {
                Program.ShowError(ex.Message);
                return false;
            }
        }

        private void RefreshTooltip()
        {
            try
            {
                AppConfig config = AppConfig.Load();
                DisplayScaleInfo info = DisplayScaleController.GetPrimaryDisplayInfo();
                ApplyTooltip(ScaleToggleService.ResolvePair(info, config));
            }
            catch
            {
                _notifyIcon.Text = "Scalora · 左键切换缩放";
            }
        }

        private void ApplyTooltip(ScalePair pair)
        {
            string text = string.Format("Scalora · {0}% ↔ {1}%", pair.DefaultPercent, pair.TargetPercent);
            _notifyIcon.Text = text.Length <= 63 ? text : text.Substring(0, 63);
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _disposed = true;
                _signalWait.Unregister(null);
                _signalWindow.DestroyHandle();

                CloseActiveFlyout();
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();

                if (_appIcon != null && _appIcon != SystemIcons.Application)
                {
                    _appIcon.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }

    internal static class ScaleToggleService
    {
        public static ScalePair ResolvePair(DisplayScaleInfo info, AppConfig config)
        {
            int defaultPercent = ResolveDefaultPercent(info, config);
            int targetPercent = ResolveTargetPercent(info, config.TargetPercent, defaultPercent);
            return new ScalePair(defaultPercent, targetPercent);
        }

        public static int ResolveDefaultPercent(DisplayScaleInfo info, AppConfig config)
        {
            if (config.DefaultPercent.HasValue && info.SupportsPercent(config.DefaultPercent.Value))
            {
                return config.DefaultPercent.Value;
            }

            return info.RecommendedPercent;
        }

        public static int ResolveTargetPercent(DisplayScaleInfo info, int? configuredTarget, int defaultPercent)
        {
            if (configuredTarget.HasValue
                && configuredTarget.Value != defaultPercent
                && info.SupportsPercent(configuredTarget.Value))
            {
                return configuredTarget.Value;
            }

            if (defaultPercent != 125 && info.SupportsPercent(125))
            {
                return 125;
            }

            if (defaultPercent != 100 && info.SupportsPercent(100))
            {
                return 100;
            }

            int[] supported = info.SupportedPercents;
            for (int i = 0; i < supported.Length; i++)
            {
                if (supported[i] != defaultPercent)
                {
                    return supported[i];
                }
            }

            return defaultPercent;
        }

        public static ScalePair Toggle(int? overrideTargetPercent)
        {
            AppConfig config = AppConfig.Load();
            DisplayScaleInfo info = DisplayScaleController.GetPrimaryDisplayInfo();

            int defaultPercent = ResolveDefaultPercent(info, config);
            int targetPercent = overrideTargetPercent.HasValue
                ? overrideTargetPercent.Value
                : ResolveTargetPercent(info, config.TargetPercent, defaultPercent);

            EnsureSupported(info, targetPercent);

            if (targetPercent == defaultPercent)
            {
                throw new InvalidOperationException(
                    string.Format("默认比例与目标比例均为 {0}%，请先调整其中一个比例。", targetPercent));
            }

            int nextPercent = (info.CurrentPercent == targetPercent) ? defaultPercent : targetPercent;
            DisplayScaleController.SetScalePercent(info, nextPercent);
            int savedTarget = overrideTargetPercent.HasValue
                ? ResolveTargetPercent(info, config.TargetPercent, defaultPercent)
                : targetPercent;
            return new ScalePair(defaultPercent, savedTarget);
        }

        public static ScalePair SetTargetAndApply(int selectedPercent)
        {
            AppConfig config = AppConfig.Load();
            DisplayScaleInfo info = DisplayScaleController.GetPrimaryDisplayInfo();
            EnsureSupported(info, selectedPercent);

            int defaultPercent = ResolveDefaultPercent(info, config);
            if (!config.DefaultPercent.HasValue)
            {
                config.DefaultPercent = defaultPercent;
            }

            // Clicking the default scale tile restores to default without overwriting the saved target scale.
            if (selectedPercent != defaultPercent)
            {
                config.TargetPercent = selectedPercent;
                config.Save();
            }

            if (info.CurrentPercent != selectedPercent)
            {
                DisplayScaleController.SetScalePercent(info, selectedPercent);
            }

            return new ScalePair(defaultPercent, ResolveTargetPercent(info, config.TargetPercent, defaultPercent));
        }

        public static ScalePair SetDefaultScale(DisplayScaleInfo info, AppConfig config, int newDefaultPercent)
        {
            EnsureSupported(info, newDefaultPercent);

            int oldDefault = ResolveDefaultPercent(info, config);
            int currentTarget = ResolveTargetPercent(info, config.TargetPercent, oldDefault);

            config.DefaultPercent = newDefaultPercent;
            if (currentTarget == newDefaultPercent)
            {
                // Swap so default and target never collide.
                config.TargetPercent = (oldDefault != newDefaultPercent)
                    ? oldDefault
                    : ResolveTargetPercent(info, null, newDefaultPercent);
            }
            else if (!config.TargetPercent.HasValue)
            {
                config.TargetPercent = currentTarget;
            }

            config.Save();
            return new ScalePair(newDefaultPercent, ResolveTargetPercent(info, config.TargetPercent, newDefaultPercent));
        }

        private static void EnsureSupported(DisplayScaleInfo info, int percent)
        {
            if (!info.SupportsPercent(percent))
            {
                throw new InvalidOperationException(
                    string.Format("当前主显示器不支持 {0}% 缩放。", percent));
            }
        }
    }

    internal sealed class AppConfig
    {
        private static readonly string ConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scalora.cfg");
        private static readonly object CacheLock = new object();
        private static AppConfig _cached;
        private static bool _cachedExists;
        private static DateTime _cachedWriteTimeUtc;

        public int? DefaultPercent { get; set; }
        public int? TargetPercent { get; set; }

        public AppConfig Clone()
        {
            return new AppConfig
            {
                DefaultPercent = DefaultPercent,
                TargetPercent = TargetPercent
            };
        }

        public static AppConfig Load()
        {
            lock (CacheLock)
            {
                bool exists = File.Exists(ConfigPath);
                if (!exists)
                {
                    if (_cached == null || _cachedExists)
                    {
                        _cached = new AppConfig();
                        _cachedExists = false;
                        _cachedWriteTimeUtc = DateTime.MinValue;
                    }
                    return _cached.Clone();
                }

                DateTime writeTimeUtc = File.GetLastWriteTimeUtc(ConfigPath);
                if (_cached != null && _cachedExists && writeTimeUtc == _cachedWriteTimeUtc)
                {
                    return _cached.Clone();
                }

                AppConfig loaded = ParseFile();
                _cached = loaded;
                _cachedExists = true;
                _cachedWriteTimeUtc = writeTimeUtc;
                return loaded.Clone();
            }
        }

        private static AppConfig ParseFile()
        {
            AppConfig config = new AppConfig();
            try
            {
                string[] lines = File.ReadAllLines(ConfigPath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    int parsed;
                    if (!int.TryParse(val, out parsed) || !DisplayScaleController.IsKnownScalePercent(parsed))
                    {
                        continue;
                    }

                    if (string.Equals(key, "default", StringComparison.OrdinalIgnoreCase))
                    {
                        config.DefaultPercent = parsed;
                    }
                    else if (string.Equals(key, "target", StringComparison.OrdinalIgnoreCase))
                    {
                        config.TargetPercent = parsed;
                    }
                }
            }
            catch
            {
            }

            return config;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder(32);
            if (DefaultPercent.HasValue)
            {
                sb.Append("default=").Append(DefaultPercent.Value).Append("\r\n");
            }
            if (TargetPercent.HasValue)
            {
                sb.Append("target=").Append(TargetPercent.Value).Append("\r\n");
            }

            lock (CacheLock)
            {
                File.WriteAllText(ConfigPath, sb.ToString());
                _cached = Clone();
                _cachedExists = true;
                _cachedWriteTimeUtc = File.GetLastWriteTimeUtc(ConfigPath);
            }
        }
    }

    internal sealed class DisplayScaleInfo
    {
        public DisplayScaleController.LUID AdapterId { get; set; }
        public uint SourceId { get; set; }
        public int MinScaleRel { get; set; }
        public int MaxScaleRel { get; set; }
        public int CurrentPercent { get; set; }
        public int RecommendedPercent { get; set; }
        public int[] SupportedPercents { get; set; }

        public bool SupportsPercent(int percent)
        {
            return Array.BinarySearch(SupportedPercents, percent) >= 0;
        }
    }

    internal static class DisplayScaleController
    {
        private const uint QdcOnlyActivePaths = 0x00000002;
        private const uint DisplayConfigModeInfoTypeSource = 1;
        private const uint DisplayConfigPathModeIdxInvalid = 0xFFFFFFFF;
        private const int DisplayConfigDeviceInfoGetDpiScale = -3;
        private const int DisplayConfigDeviceInfoSetDpiScale = -4;
        private const int ErrorInsufficientBuffer = 122;

        private static readonly int[] DpiScaleTable =
        {
            100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500
        };

        public const string KnownScalesText = "100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500";

        private static readonly uint SizeOfDpiScaleGet = (uint)Marshal.SizeOf(typeof(DISPLAYCONFIG_SOURCE_DPI_SCALE_GET));
        private static readonly uint SizeOfDpiScaleSet = (uint)Marshal.SizeOf(typeof(DISPLAYCONFIG_SOURCE_DPI_SCALE_SET));

        [StructLayout(LayoutKind.Sequential)]
        internal struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        private struct DISPLAYCONFIG_PATH_INFO
        {
            [FieldOffset(0)] public LUID sourceAdapterId;
            [FieldOffset(8)] public uint sourceId;
            [FieldOffset(12)] public uint sourceModeInfoIdx;
        }

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct DISPLAYCONFIG_MODE_INFO
        {
            [FieldOffset(0)] public uint infoType;
            [FieldOffset(28)] public int sourcePositionX;
            [FieldOffset(32)] public int sourcePositionY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
        {
            public int type;
            public uint size;
            public LUID adapterId;
            public uint id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_SOURCE_DPI_SCALE_GET
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public int minScaleRel;
            public int curScaleRel;
            public int maxScaleRel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_SOURCE_DPI_SCALE_SET
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public int scaleRel;
        }

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(
            uint flags,
            out uint numPathArrayElements,
            out uint numModeInfoArrayElements);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(
            uint flags,
            ref uint numPathArrayElements,
            [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
            ref uint numModeInfoArrayElements,
            [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            IntPtr currentTopologyId);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DPI_SCALE_GET requestPacket);

        [DllImport("user32.dll")]
        private static extern int DisplayConfigSetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DPI_SCALE_SET setPacket);

        public static bool IsKnownScalePercent(int percent)
        {
            return Array.BinarySearch(DpiScaleTable, percent) >= 0;
        }

        public static DisplayScaleInfo GetPrimaryDisplayInfo()
        {
            DISPLAYCONFIG_PATH_INFO[] paths = null;
            DISPLAYCONFIG_MODE_INFO[] modes = null;
            uint pathCount = 0;
            uint modeCount = 0;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                CheckWin32(GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out pathCount, out modeCount), "获取显示器缓冲区大小");
                paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                int status = QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (status == 0)
                {
                    break;
                }

                if (status != ErrorInsufficientBuffer || attempt == 2)
                {
                    CheckWin32(status, "查询显示器配置");
                }
            }

            bool foundPrimary = false;
            LUID primaryAdapter = default(LUID);
            uint primarySourceId = 0;

            for (int i = 0; i < pathCount; i++)
            {
                uint modeIdx = paths[i].sourceModeInfoIdx;
                if (modeIdx == DisplayConfigPathModeIdxInvalid || modeIdx >= modeCount)
                {
                    continue;
                }

                DISPLAYCONFIG_MODE_INFO mode = modes[modeIdx];
                if (mode.infoType == DisplayConfigModeInfoTypeSource
                    && mode.sourcePositionX == 0
                    && mode.sourcePositionY == 0)
                {
                    primaryAdapter = paths[i].sourceAdapterId;
                    primarySourceId = paths[i].sourceId;
                    foundPrimary = true;
                    break;
                }
            }

            if (!foundPrimary)
            {
                throw new InvalidOperationException("未找到活动的主显示器，未修改任何设置。");
            }

            DISPLAYCONFIG_SOURCE_DPI_SCALE_GET dpiGet = new DISPLAYCONFIG_SOURCE_DPI_SCALE_GET
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DisplayConfigDeviceInfoGetDpiScale,
                    size = SizeOfDpiScaleGet,
                    adapterId = primaryAdapter,
                    id = primarySourceId
                }
            };
            CheckWin32(DisplayConfigGetDeviceInfo(ref dpiGet), "读取主显示器缩放");

            int maxIndex = Math.Min(dpiGet.maxScaleRel - dpiGet.minScaleRel, DpiScaleTable.Length - 1);
            if (maxIndex < 0)
            {
                throw new InvalidOperationException("主显示器返回了无效的缩放范围。");
            }

            int[] supported = new int[maxIndex + 1];
            Array.Copy(DpiScaleTable, 0, supported, 0, supported.Length);

            int curIndex = Clamp(dpiGet.curScaleRel - dpiGet.minScaleRel, 0, maxIndex);
            int recIndex = Clamp(-dpiGet.minScaleRel, 0, maxIndex);

            return new DisplayScaleInfo
            {
                AdapterId = primaryAdapter,
                SourceId = primarySourceId,
                MinScaleRel = dpiGet.minScaleRel,
                MaxScaleRel = dpiGet.maxScaleRel,
                CurrentPercent = DpiScaleTable[curIndex],
                RecommendedPercent = DpiScaleTable[recIndex],
                SupportedPercents = supported
            };
        }

        public static void SetScalePercent(DisplayScaleInfo info, int targetPercent)
        {
            int index = Array.BinarySearch(DpiScaleTable, targetPercent);
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException("targetPercent", "不支持的缩放比例：" + targetPercent + "%");
            }

            int targetRel = info.MinScaleRel + index;
            if (targetRel < info.MinScaleRel || targetRel > info.MaxScaleRel)
            {
                throw new InvalidOperationException(
                    string.Format("当前主显示器不支持 {0}% 缩放。", targetPercent));
            }

            DISPLAYCONFIG_SOURCE_DPI_SCALE_SET dpiSet = new DISPLAYCONFIG_SOURCE_DPI_SCALE_SET
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DisplayConfigDeviceInfoSetDpiScale,
                    size = SizeOfDpiScaleSet,
                    adapterId = info.AdapterId,
                    id = info.SourceId
                },
                scaleRel = targetRel
            };
            CheckWin32(DisplayConfigSetDeviceInfo(ref dpiSet), "设置主显示器缩放");
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static void CheckWin32(int status, string action)
        {
            if (status != 0)
            {
                throw new InvalidOperationException(string.Format("{0}失败（错误码：{1}）", action, status));
            }
        }
    }

    internal sealed class FluentTheme
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaBorderColor = 34;
        private const int DwmwcpRound = 2;
        private const uint MonitorDefaultToNearest = 2;
        private const int MdtEffectiveDpi = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        // Warm Espresso & Terracotta (Dark)
        private static readonly FluentTheme DarkPalette = new FluentTheme
        {
            IsDark = true,
            Background = Color.FromArgb(28, 26, 24),
            Border = Color.FromArgb(49, 44, 39),
            Divider = Color.FromArgb(43, 39, 35),
            SegmentTrack = Color.FromArgb(20, 18, 16),
            SegmentTrackBorder = Color.FromArgb(39, 35, 31),
            SegmentActive = Color.FromArgb(42, 38, 34),
            SegmentActiveBorder = Color.FromArgb(60, 54, 48),
            Surface = Color.FromArgb(37, 34, 31),
            SurfaceBorder = Color.FromArgb(51, 46, 41),
            SurfaceHover = Color.FromArgb(47, 43, 39),
            SurfacePressed = Color.FromArgb(31, 28, 25),
            BadgeBackground = Color.FromArgb(39, 35, 31),
            BadgeBorder = Color.FromArgb(53, 48, 42),
            Text = Color.FromArgb(245, 239, 230),
            MutedText = Color.FromArgb(163, 152, 140),
            DotAccent = Color.FromArgb(224, 130, 97),
            TileSelectedFill = Color.FromArgb(43, 217, 119, 87),
            TileSelectedHover = Color.FromArgb(64, 217, 119, 87),
            TileSelectedPressed = Color.FromArgb(34, 217, 119, 87),
            TileSelectedBorder = Color.FromArgb(217, 119, 87),
            TileSelectedText = Color.FromArgb(246, 177, 152),
            Accent = Color.FromArgb(200, 103, 71),
            AccentHover = Color.FromArgb(217, 119, 87),
            AccentPressed = Color.FromArgb(180, 88, 58),
            AccentBorder = Color.FromArgb(20, 255, 255, 255),
            AccentText = Color.FromArgb(255, 251, 247),
            SecondaryRing = Color.FromArgb(87, 78, 70)
        };

        // Warm Ivory & Terracotta (Light)
        private static readonly FluentTheme LightPalette = new FluentTheme
        {
            IsDark = false,
            Background = Color.FromArgb(247, 244, 238),
            Border = Color.FromArgb(229, 223, 213),
            Divider = Color.FromArgb(234, 228, 218),
            SegmentTrack = Color.FromArgb(237, 232, 223),
            SegmentTrackBorder = Color.FromArgb(226, 220, 210),
            SegmentActive = Color.FromArgb(255, 253, 249),
            SegmentActiveBorder = Color.FromArgb(223, 216, 204),
            Surface = Color.FromArgb(255, 253, 249),
            SurfaceBorder = Color.FromArgb(231, 225, 214),
            SurfaceHover = Color.FromArgb(242, 237, 228),
            SurfacePressed = Color.FromArgb(232, 225, 213),
            BadgeBackground = Color.FromArgb(239, 234, 225),
            BadgeBorder = Color.FromArgb(227, 221, 210),
            Text = Color.FromArgb(36, 32, 28),
            MutedText = Color.FromArgb(123, 114, 104),
            DotAccent = Color.FromArgb(201, 100, 66),
            TileSelectedFill = Color.FromArgb(251, 240, 235),
            TileSelectedHover = Color.FromArgb(246, 228, 220),
            TileSelectedPressed = Color.FromArgb(238, 216, 206),
            TileSelectedBorder = Color.FromArgb(201, 100, 66),
            TileSelectedText = Color.FromArgb(181, 83, 51),
            Accent = Color.FromArgb(201, 100, 66),
            AccentHover = Color.FromArgb(181, 85, 53),
            AccentPressed = Color.FromArgb(158, 71, 42),
            AccentBorder = Color.Transparent,
            AccentText = Color.FromArgb(255, 253, 249),
            SecondaryRing = Color.FromArgb(196, 185, 170)
        };

        public bool IsDark { get; private set; }
        public Color Background { get; private set; }
        public Color Border { get; private set; }
        public Color Divider { get; private set; }
        public Color SegmentTrack { get; private set; }
        public Color SegmentTrackBorder { get; private set; }
        public Color SegmentActive { get; private set; }
        public Color SegmentActiveBorder { get; private set; }
        public Color Surface { get; private set; }
        public Color SurfaceBorder { get; private set; }
        public Color SurfaceHover { get; private set; }
        public Color SurfacePressed { get; private set; }
        public Color BadgeBackground { get; private set; }
        public Color BadgeBorder { get; private set; }
        public Color Text { get; private set; }
        public Color MutedText { get; private set; }
        public Color DotAccent { get; private set; }
        public Color TileSelectedFill { get; private set; }
        public Color TileSelectedHover { get; private set; }
        public Color TileSelectedPressed { get; private set; }
        public Color TileSelectedBorder { get; private set; }
        public Color TileSelectedText { get; private set; }
        public Color Accent { get; private set; }
        public Color AccentHover { get; private set; }
        public Color AccentPressed { get; private set; }
        public Color AccentBorder { get; private set; }
        public Color AccentText { get; private set; }
        public Color SecondaryRing { get; private set; }

        private FluentTheme()
        {
        }

        public static FluentTheme FromSystem()
        {
            return IsSystemDarkTheme() ? DarkPalette : LightPalette;
        }

        private static bool IsSystemDarkTheme()
        {
            try
            {
                const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                object val = Registry.GetValue(key, "SystemUsesLightTheme", null)
                    ?? Registry.GetValue(key, "AppsUseLightTheme", null);

                if (val is int)
                {
                    return ((int)val) == 0;
                }
            }
            catch
            {
            }

            return false;
        }

        public static float GetDpiScaleAtPoint(Point point)
        {
            try
            {
                POINT pt = new POINT { X = point.X, Y = point.Y };
                IntPtr hMonitor = MonitorFromPoint(pt, MonitorDefaultToNearest);
                if (hMonitor != IntPtr.Zero)
                {
                    uint dpiX;
                    uint dpiY;
                    if (GetDpiForMonitor(hMonitor, MdtEffectiveDpi, out dpiX, out dpiY) == 0 && dpiX >= 96)
                    {
                        return dpiX / 96f;
                    }
                }
            }
            catch
            {
            }

            return 1f;
        }

        public static void ApplyDwmWindowStyle(IntPtr hwnd, FluentTheme theme)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            try
            {
                int darkMode = theme.IsDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

                int corner = DwmwcpRound;
                DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));

                int borderColorRef = theme.Border.R | (theme.Border.G << 8) | (theme.Border.B << 16);
                DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColorRef, sizeof(int));
            }
            catch
            {
            }
        }
    }

    internal sealed class FluentFlyoutForm : Form
    {
        private const int WsExToolWindow = 0x00000080;
        private const int WsExTopMost = 0x00000008;

        private const TextFormatFlags BaseTextFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        private const TextFormatFlags LeftTextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | BaseTextFlags;
        private const TextFormatFlags CenterTextFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | BaseTextFlags;
        private const TextFormatFlags ErrorTextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private enum EditMode
        {
            Target,
            Default
        }

        private enum HitKind
        {
            TabTarget,
            TabDefault,
            ScaleTile,
            ToggleAction,
            ExitAction
        }

        private sealed class HitButton : IDisposable
        {
            public Rectangle Bounds;
            public string Label;
            public HitKind Kind;
            public int ScaleValue;
            public bool IsPrimary;
            public bool HasSecondaryRing;
            public bool Enabled;
            public GraphicsPath FillPath;
            public GraphicsPath BorderPath;
            public GraphicsPath SelectedBorderPath;

            public void Dispose()
            {
                if (FillPath != null) FillPath.Dispose();
                if (BorderPath != null) BorderPath.Dispose();
                if (SelectedBorderPath != null) SelectedBorderPath.Dispose();
            }
        }

        private readonly Point _anchor;
        private readonly float _scale;
        private readonly float _borderWidth;
        private readonly float _selectedTileBorderWidth;
        private readonly FluentTheme _theme;
        private readonly DisplayScaleInfo _info;
        private readonly string _errorMessage;
        private readonly Action<int> _onSelectTarget;
        private readonly Func<DisplayScaleInfo, AppConfig, int, AppConfig> _onSelectDefault;
        private readonly Action _onToggle;
        private readonly Action _onExit;
        private readonly List<HitButton> _buttons = new List<HitButton>();
        private readonly Dictionary<int, SolidBrush> _brushCache = new Dictionary<int, SolidBrush>();
        private readonly Dictionary<long, Pen> _penCache = new Dictionary<long, Pen>();

        private readonly Font _titleFont;
        private readonly Font _labelFont;
        private readonly Font _tabFont;
        private readonly Font _tabBoldFont;
        private readonly Font _tileFont;
        private readonly Font _tileBoldFont;
        private readonly Font _actionFont;

        private AppConfig _config;
        private EditMode _mode = EditMode.Target;
        private int _defaultPercent;
        private int _targetPercent;

        private Rectangle _headerRect;
        private Rectangle _titleRect;
        private Rectangle _dotRect;
        private Rectangle _badgeRect;
        private string _badgeText;
        private Rectangle _segmentTrackRect;
        private Rectangle _hintRect;
        private Rectangle _errorRect;
        private int _dividerY;

        private GraphicsPath _badgeFillPath;
        private GraphicsPath _badgeBorderPath;
        private GraphicsPath _segmentTrackFillPath;
        private GraphicsPath _segmentTrackBorderPath;

        private int _hoveredIndex = -1;
        private int _pressedIndex = -1;
        private bool _closing;

        public FluentFlyoutForm(
            Point anchor,
            DisplayScaleInfo info,
            AppConfig config,
            string errorMessage,
            Action<int> onSelectTarget,
            Func<DisplayScaleInfo, AppConfig, int, AppConfig> onSelectDefault,
            Action onToggle,
            Action onExit)
        {
            _anchor = anchor;
            _info = info;
            _config = config;
            _errorMessage = errorMessage;
            _onSelectTarget = onSelectTarget;
            _onSelectDefault = onSelectDefault;
            _onToggle = onToggle;
            _onExit = onExit;

            _theme = FluentTheme.FromSystem();
            _scale = FluentTheme.GetDpiScaleAtPoint(anchor);
            _borderWidth = Math.Max(1f, 0.85f * _scale);
            _selectedTileBorderWidth = Math.Max(1f, 1.0f * _scale);

            _titleFont = new Font("Microsoft YaHei UI", 13.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _labelFont = new Font("Microsoft YaHei UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _tabFont = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _tabBoldFont = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _tileFont = new Font("Segoe UI", 13f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _tileBoldFont = new Font("Segoe UI", 13f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _actionFont = new Font("Microsoft YaHei UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = _theme.Background;
            ForeColor = _theme.Text;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);

            BuildLayout();
            RefreshButtonStates();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WsExToolWindow | WsExTopMost;
                return cp;
            }
        }

        private int Px(float logicalPx)
        {
            return (int)Math.Round(logicalPx * _scale);
        }

        private void BuildLayout()
        {
            int cardW = Px(284);
            int pad = Px(16);
            int contentW = cardW - pad * 2;
            int y = pad;

            // Header row
            int headerH = Px(24);
            _headerRect = new Rectangle(pad, y, contentW, headerH);

            int dotSize = Px(9);
            _dotRect = new Rectangle(pad, y + (headerH - dotSize) / 2, dotSize, dotSize);
            int titleX = pad + dotSize + Px(8);
            _titleRect = new Rectangle(titleX, y, contentW - dotSize - Px(8), headerH);

            y += headerH + Px(12);

            bool hasDisplayInfo = (_info != null && _info.SupportedPercents != null && _info.SupportedPercents.Length > 0);
            if (_info != null)
            {
                _badgeText = string.Format("当前 {0}%", _info.CurrentPercent);
                Size badgeTextSize = TextRenderer.MeasureText(
                    _badgeText,
                    _labelFont,
                    new Size(int.MaxValue, int.MaxValue),
                    BaseTextFlags);
                int badgeW = badgeTextSize.Width + Px(14);
                int badgeH = Px(22);
                _badgeRect = new Rectangle(
                    _headerRect.Right - badgeW,
                    _headerRect.Y + (_headerRect.Height - badgeH) / 2,
                    badgeW,
                    badgeH);
                _badgeFillPath = CreateRoundedRect(_badgeRect, badgeH / 2f);
                _badgeBorderPath = CreateInsetRoundedRect(_badgeRect, badgeH / 2f, _borderWidth);
            }

            if (hasDisplayInfo)
            {
                // Segmented mode switch
                int segH = Px(34);
                int segPad = Px(3);
                _segmentTrackRect = new Rectangle(pad, y, contentW, segH);
                float trackRadius = Px(9);
                _segmentTrackFillPath = CreateRoundedRect(_segmentTrackRect, trackRadius);
                _segmentTrackBorderPath = CreateInsetRoundedRect(_segmentTrackRect, trackRadius, _borderWidth);

                int innerW = contentW - segPad * 2;
                int tabGap = Px(3);
                int tabW = (innerW - tabGap) / 2;
                int tabH = segH - segPad * 2;
                float tabRadius = Px(6.5f);

                AddButton(new Rectangle(pad + segPad, y + segPad, tabW, tabH), HitKind.TabTarget, 0, tabRadius, false);

                int rightTabX = pad + segPad + tabW + tabGap;
                AddButton(new Rectangle(rightTabX, y + segPad, pad + contentW - segPad - rightTabX, tabH), HitKind.TabDefault, 0, tabRadius, false);

                y += segH + Px(10);

                // Subtle one-line mode hint
                int hintH = Px(16);
                _hintRect = new Rectangle(pad, y, contentW, hintH);
                y += hintH + Px(8);

                // 3-column symmetric scale grid
                int cols = 3;
                int gap = Px(8);
                int tileW = (contentW - gap * (cols - 1)) / cols;
                int tileH = Px(36);
                int count = _info.SupportedPercents.Length;
                int rows = (count + cols - 1) / cols;
                float tileRadius = Px(8);

                for (int i = 0; i < count; i++)
                {
                    int row = i / cols;
                    int col = i % cols;
                    int tx = pad + col * (tileW + gap);
                    int ty = y + row * (tileH + gap);
                    int w = (col == cols - 1) ? (pad + contentW - tx) : tileW;
                    int pct = _info.SupportedPercents[i];

                    HitButton tile = AddButton(new Rectangle(tx, ty, w, tileH), HitKind.ScaleTile, pct, tileRadius, true);
                    tile.Label = pct + "%";
                }

                y += rows * tileH + Math.Max(0, rows - 1) * gap + Px(14);
            }
            else
            {
                int errH = Px(42);
                _errorRect = new Rectangle(pad, y, contentW, errH);
                y += errH + Px(14);
            }

            _dividerY = y;
            y += 1 + Px(13);

            // Footer: primary toggle button + compact exit button
            int btnH = Px(36);
            int btnGap = Px(8);
            int exitW = Px(68);
            float btnRadius = Px(8);

            if (_info != null)
            {
                int toggleW = contentW - exitW - btnGap;
                AddButton(new Rectangle(pad, y, toggleW, btnH), HitKind.ToggleAction, 0, btnRadius, false);

                HitButton exitBtn = AddButton(new Rectangle(pad + toggleW + btnGap, y, exitW, btnH), HitKind.ExitAction, 0, btnRadius, false);
                exitBtn.Label = "退出";
            }
            else
            {
                HitButton exitBtn = AddButton(new Rectangle(pad, y, contentW, btnH), HitKind.ExitAction, 0, btnRadius, false);
                exitBtn.Label = "退出";
            }

            y += btnH + pad;
            ClientSize = new Size(cardW, y);
        }

        private HitButton AddButton(Rectangle bounds, HitKind kind, int scaleValue, float radius, bool needsSelectedStroke)
        {
            HitButton btn = new HitButton
            {
                Bounds = bounds,
                Kind = kind,
                ScaleValue = scaleValue,
                Enabled = true,
                FillPath = CreateRoundedRect(bounds, radius),
                BorderPath = CreateInsetRoundedRect(bounds, radius, _borderWidth),
                SelectedBorderPath = needsSelectedStroke
                    ? CreateInsetRoundedRect(bounds, radius, _selectedTileBorderWidth)
                    : null
            };
            _buttons.Add(btn);
            return btn;
        }

        private void RefreshButtonStates()
        {
            if (_info != null && _info.SupportedPercents != null && _info.SupportedPercents.Length > 0)
            {
                ScalePair pair = ScaleToggleService.ResolvePair(_info, _config);
                _defaultPercent = pair.DefaultPercent;
                _targetPercent = pair.TargetPercent;
            }

            bool canToggle = (_info != null && _targetPercent != _defaultPercent);

            for (int i = 0; i < _buttons.Count; i++)
            {
                HitButton btn = _buttons[i];
                switch (btn.Kind)
                {
                    case HitKind.TabTarget:
                        btn.Label = string.Format("目标 · {0}%", _targetPercent);
                        btn.IsPrimary = (_mode == EditMode.Target);
                        break;

                    case HitKind.TabDefault:
                        btn.Label = string.Format("默认 · {0}%", _defaultPercent);
                        btn.IsPrimary = (_mode == EditMode.Default);
                        break;

                    case HitKind.ScaleTile:
                        bool isSelected = (_mode == EditMode.Target)
                            ? (btn.ScaleValue == _targetPercent)
                            : (btn.ScaleValue == _defaultPercent);
                        bool isOtherAnchor = (_mode == EditMode.Target)
                            ? (btn.ScaleValue == _defaultPercent)
                            : (btn.ScaleValue == _targetPercent);
                        btn.IsPrimary = isSelected;
                        btn.HasSecondaryRing = isOtherAnchor && !isSelected;
                        break;

                    case HitKind.ToggleAction:
                        btn.IsPrimary = true;
                        btn.Enabled = canToggle;
                        if (!canToggle)
                        {
                            btn.Label = string.Format("当前已是 {0}%", _info.CurrentPercent);
                        }
                        else if (_info.CurrentPercent == _targetPercent)
                        {
                            btn.Label = string.Format("恢复默认 ({0}%)", _defaultPercent);
                        }
                        else
                        {
                            btn.Label = string.Format("切换至 {0}%", _targetPercent);
                        }
                        break;
                }
            }
        }

        public void ShowAtAnchor()
        {
            Rectangle wa = Screen.FromPoint(_anchor).WorkingArea;
            int margin = Px(10);

            int x = _anchor.X - Width / 2;
            int y = _anchor.Y - Height - Px(12);
            if (y < wa.Top + margin)
            {
                y = _anchor.Y + Px(12);
            }

            x = Math.Max(wa.Left + margin, Math.Min(x, wa.Right - margin - Width));
            y = Math.Max(wa.Top + margin, Math.Min(y, wa.Bottom - margin - Height));

            Location = new Point(x, y);
            Show();
            SetForegroundWindow(Handle);
            Activate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            FluentTheme.ApplyDwmWindowStyle(Handle, _theme);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!_closing && !IsDisposed)
            {
                _closing = true;
                Close();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void InvalidateButton(int index)
        {
            if (index >= 0 && index < _buttons.Count)
            {
                Rectangle r = _buttons[index].Bounds;
                r.Inflate(2, 2);
                Invalidate(r);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Location);
            if (idx != _hoveredIndex)
            {
                int prev = _hoveredIndex;
                _hoveredIndex = idx;
                Cursor = (idx >= 0 && _buttons[idx].Enabled) ? Cursors.Hand : Cursors.Default;
                InvalidateButton(prev);
                InvalidateButton(idx);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredIndex != -1 || _pressedIndex != -1)
            {
                int prevHover = _hoveredIndex;
                int prevPress = _pressedIndex;
                _hoveredIndex = -1;
                _pressedIndex = -1;
                Cursor = Cursors.Default;
                InvalidateButton(prevHover);
                if (prevPress != prevHover)
                {
                    InvalidateButton(prevPress);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            int idx = HitTest(e.Location);
            if (idx >= 0 && _buttons[idx].Enabled)
            {
                _pressedIndex = idx;
                InvalidateButton(idx);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            int clicked = _pressedIndex;
            if (clicked < 0)
            {
                return;
            }

            _pressedIndex = -1;
            int over = HitTest(e.Location);

            if (clicked != over || !_buttons[clicked].Enabled)
            {
                InvalidateButton(clicked);
                return;
            }

            HitButton btn = _buttons[clicked];
            switch (btn.Kind)
            {
                case HitKind.TabTarget:
                case HitKind.TabDefault:
                    EditMode nextMode = (btn.Kind == HitKind.TabTarget) ? EditMode.Target : EditMode.Default;
                    if (_mode != nextMode)
                    {
                        _mode = nextMode;
                        RefreshButtonStates();
                        Invalidate();
                    }
                    else
                    {
                        InvalidateButton(clicked);
                    }
                    break;

                case HitKind.ScaleTile:
                    if (_mode == EditMode.Target)
                    {
                        _closing = true;
                        _onSelectTarget(btn.ScaleValue);
                    }
                    else
                    {
                        _config = _onSelectDefault(_info, _config, btn.ScaleValue);
                        if (IsDisposed)
                        {
                            return;
                        }
                        _mode = EditMode.Target;
                        RefreshButtonStates();
                        Invalidate();
                    }
                    break;

                case HitKind.ToggleAction:
                    _closing = true;
                    _onToggle();
                    break;

                case HitKind.ExitAction:
                    _closing = true;
                    _onExit();
                    break;
            }
        }

        private int HitTest(Point pt)
        {
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (_buttons[i].Bounds.Contains(pt))
                {
                    return i;
                }
            }

            return -1;
        }

        private SolidBrush GetBrush(Color color)
        {
            int key = color.ToArgb();
            SolidBrush brush;
            if (!_brushCache.TryGetValue(key, out brush))
            {
                brush = new SolidBrush(color);
                _brushCache[key] = brush;
            }
            return brush;
        }

        private Pen GetPen(Color color, float width)
        {
            long key = ((long)(uint)color.ToArgb() << 32) | (uint)Math.Round(width * 100f);
            Pen pen;
            if (!_penCache.TryGetValue(key, out pen))
            {
                pen = new Pen(color, width);
                _penCache[key] = pen;
            }
            return pen;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = e.ClipRectangle;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_theme.Background);

            // Header: accent dot + title + current scale pill badge
            if (clip.IntersectsWith(_headerRect))
            {
                g.FillEllipse(GetBrush(_theme.DotAccent), _dotRect);
                TextRenderer.DrawText(g, "Scalora", _titleFont, _titleRect, _theme.Text, LeftTextFlags);

                if (_badgeFillPath != null)
                {
                    FillAndStrokePath(g, _badgeFillPath, _badgeBorderPath, _theme.BadgeBackground, _theme.BadgeBorder, _borderWidth);
                    TextRenderer.DrawText(g, _badgeText, _labelFont, _badgeRect, _theme.MutedText, CenterTextFlags);
                }
            }

            if (_segmentTrackFillPath != null)
            {
                // Segmented control background track
                if (clip.IntersectsWith(_segmentTrackRect))
                {
                    FillAndStrokePath(g, _segmentTrackFillPath, _segmentTrackBorderPath, _theme.SegmentTrack, _theme.SegmentTrackBorder, _borderWidth);
                }

                // Subtle mode hint
                if (clip.IntersectsWith(_hintRect))
                {
                    string hintText = (_mode == EditMode.Target)
                        ? "点击设为目标比例并立即切换"
                        : "点击选择本机默认最佳比例";
                    TextRenderer.DrawText(g, hintText, _labelFont, _hintRect, _theme.MutedText, LeftTextFlags);
                }
            }
            else if (clip.IntersectsWith(_errorRect))
            {
                TextRenderer.DrawText(
                    g,
                    "读取主显示器失败：" + (_errorMessage ?? "未知错误"),
                    _labelFont,
                    _errorRect,
                    _theme.MutedText,
                    ErrorTextFlags);
            }

            // Divider line
            if (clip.Top <= _dividerY + 1 && clip.Bottom >= _dividerY - 1)
            {
                g.DrawLine(GetPen(_theme.Divider, 1f), _headerRect.Left, _dividerY, _headerRect.Right, _dividerY);
            }

            // Buttons (segment tabs + scale grid + footer actions)
            for (int i = 0; i < _buttons.Count; i++)
            {
                HitButton btn = _buttons[i];
                Rectangle paddedBounds = btn.Bounds;
                paddedBounds.Inflate(2, 2);
                if (!clip.IntersectsWith(paddedBounds))
                {
                    continue;
                }

                bool isHovered = (i == _hoveredIndex && btn.Enabled);
                bool isPressed = (i == _pressedIndex && btn.Enabled);

                if (btn.Kind == HitKind.TabTarget || btn.Kind == HitKind.TabDefault)
                {
                    DrawSegmentTab(g, btn, isHovered);
                    continue;
                }

                Color fill;
                Color border;
                Color fg;
                float strokeWidth = _borderWidth;
                GraphicsPath borderPath = btn.BorderPath;

                if (!btn.Enabled)
                {
                    fill = _theme.Surface;
                    border = _theme.SurfaceBorder;
                    fg = _theme.MutedText;
                }
                else if (btn.Kind == HitKind.ScaleTile && btn.IsPrimary)
                {
                    fill = isPressed
                        ? _theme.TileSelectedPressed
                        : (isHovered ? _theme.TileSelectedHover : _theme.TileSelectedFill);
                    border = _theme.TileSelectedBorder;
                    fg = _theme.TileSelectedText;
                    strokeWidth = _selectedTileBorderWidth;
                    borderPath = btn.SelectedBorderPath;
                }
                else if (btn.IsPrimary)
                {
                    fill = isPressed ? _theme.AccentPressed : (isHovered ? _theme.AccentHover : _theme.Accent);
                    border = _theme.AccentBorder;
                    fg = _theme.AccentText;
                }
                else
                {
                    fill = isPressed ? _theme.SurfacePressed : (isHovered ? _theme.SurfaceHover : _theme.Surface);
                    border = btn.HasSecondaryRing ? _theme.SecondaryRing : _theme.SurfaceBorder;
                    fg = (btn.Kind == HitKind.ExitAction && !isHovered) ? _theme.MutedText : _theme.Text;
                }

                FillAndStrokePath(g, btn.FillPath, borderPath, fill, border, strokeWidth);

                Font drawFont = (btn.Kind == HitKind.ScaleTile)
                    ? (btn.IsPrimary ? _tileBoldFont : _tileFont)
                    : _actionFont;

                TextRenderer.DrawText(g, btn.Label, drawFont, btn.Bounds, fg, CenterTextFlags);
            }
        }

        private void DrawSegmentTab(Graphics g, HitButton btn, bool isHovered)
        {
            if (btn.IsPrimary)
            {
                FillAndStrokePath(g, btn.FillPath, btn.BorderPath, _theme.SegmentActive, _theme.SegmentActiveBorder, _borderWidth);
            }
            else if (isHovered)
            {
                FillAndStrokePath(g, btn.FillPath, null, _theme.Surface, Color.Transparent, _borderWidth);
            }

            Color fg = (btn.IsPrimary || isHovered) ? _theme.Text : _theme.MutedText;
            Font font = btn.IsPrimary ? _tabBoldFont : _tabFont;
            TextRenderer.DrawText(g, btn.Label, font, btn.Bounds, fg, CenterTextFlags);
        }

        private void FillAndStrokePath(Graphics g, GraphicsPath fillPath, GraphicsPath borderPath, Color fill, Color border, float borderWidth)
        {
            g.FillPath(GetBrush(fill), fillPath);
            if (border.A > 0 && borderPath != null)
            {
                g.DrawPath(GetPen(border, borderWidth), borderPath);
            }
        }

        private static GraphicsPath CreateInsetRoundedRect(Rectangle bounds, float radius, float borderWidth)
        {
            float inset = Math.Max(0.5f, borderWidth * 0.5f);
            RectangleF insetRect = new RectangleF(
                bounds.X + inset,
                bounds.Y + inset,
                bounds.Width - inset * 2f,
                bounds.Height - inset * 2f);
            return CreateRoundedRect(insetRect, Math.Max(1f, radius - inset));
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;

            GraphicsPath path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
                _labelFont.Dispose();
                _tabFont.Dispose();
                _tabBoldFont.Dispose();
                _tileFont.Dispose();
                _tileBoldFont.Dispose();
                _actionFont.Dispose();

                if (_badgeFillPath != null) _badgeFillPath.Dispose();
                if (_badgeBorderPath != null) _badgeBorderPath.Dispose();
                if (_segmentTrackFillPath != null) _segmentTrackFillPath.Dispose();
                if (_segmentTrackBorderPath != null) _segmentTrackBorderPath.Dispose();

                for (int i = 0; i < _buttons.Count; i++)
                {
                    _buttons[i].Dispose();
                }
                _buttons.Clear();

                foreach (SolidBrush brush in _brushCache.Values)
                {
                    brush.Dispose();
                }
                _brushCache.Clear();

                foreach (Pen pen in _penCache.Values)
                {
                    pen.Dispose();
                }
                _penCache.Clear();
            }

            base.Dispose(disposing);
        }
    }
}
