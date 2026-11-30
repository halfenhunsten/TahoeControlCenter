using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace TahoeControlCenter.Services;

public readonly record struct PillBackdropRect(float X, float Y, float W, float H, float CornerRadiusPx);

public sealed unsafe class DwmBackdropHost : IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_HIDE = 0;

    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_HOSTBACKDROP = 5;
    private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;

    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IID_IInspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    private static readonly Guid IID_IGraphicsEffect = new("CB51C0CE-8FE6-4636-B202-861FAA07D8F3");
    private static readonly Guid IID_IGraphicsEffectSource = new("2D8F9DDC-4339-4EB9-9216-F9DEB75658A2");
    private static readonly Guid IID_IGraphicsEffectD2D1Interop = new("2FC57384-A068-44D7-A331-30982FCF7177");
    private static readonly Guid IID_ICompositorDesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
    private static readonly Guid IID_IPropertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");

    private static readonly Guid CLSID_D2D1GaussianBlur = new("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");
    private static readonly Guid CLSID_D2D1Saturation = new("5CB2D9CF-327D-459F-A0CE-40C0B2086BF7");

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;
        public int apartmentType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(
        DispatcherQueueOptions options,
        out IntPtr dispatcherQueueController);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        int dwExStyle,
        string lpClassName,
        string lpWindowName,
        int dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string? sourceString, uint length, out IntPtr hstring);

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private static WndProcDelegate? _wndProcKeepAlive;
    private static ushort _atom;

    private IntPtr _dispatcherQueueController;
    private IntPtr _backdropHwnd;
    private Compositor? _compositor;
    private DesktopWindowTarget? _target;
    private ContainerVisual? _rootContainer;
    private CompositionEffectFactory? _effectFactory;
    private CompositionEffectBrush? _blurBrush;
    private CompositionBackdropBrush? _hostBackdropBrush;

    private bool _initialized;
    private bool _isShown;
    private bool _disposed;
    private int _lastX, _lastY, _lastW, _lastH;
    private List<PillBackdropRect> _lastPills = new();
    private float _currentBlur = 0.0f;
    private float _currentSaturation = 2.0f;
    private bool _canAnimateBlur;
    private bool _canAnimateSaturation;
    private string _blurPropName = "Blur.BlurAmount";

    public bool IsReady => _initialized && _blurBrush != null && _rootContainer != null && _backdropHwnd != IntPtr.Zero;

    public string GetFactoryLoadState() =>
        _effectFactory == null ? "null" : $"{_effectFactory.LoadStatus} (Err={_effectFactory.ExtendedError?.Message ?? "none"})";

    public (bool Success, string Detail) Initialize(float initialBlur = 0.0f, float initialSaturation = 2.0f)
    {
        if (_initialized)
            return (IsReady, IsReady ? "Already initialized" : "Previously failed");

        _initialized = true;
        _currentBlur = Math.Clamp(initialBlur, 0f, 100f);
        _currentSaturation = Math.Clamp(initialSaturation, 0f, 3.0f);
        try
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() == null)
            {
                var opts = new DispatcherQueueOptions
                {
                    dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
                    threadType = 2, // DQTYPE_THREAD_CURRENT
                    apartmentType = 2 // DQTAT_COM_STA
                };
                int dqHr = CreateDispatcherQueueController(opts, out _dispatcherQueueController);
                if (dqHr != 0 && Windows.System.DispatcherQueue.GetForCurrentThread() == null)
                    return (false, $"CreateDispatcherQueueController hr=0x{dqHr:X8}");
            }

            _backdropHwnd = CreateBackdropWindow();
            if (_backdropHwnd == IntPtr.Zero)
                return (false, $"CreateWindowExW failed: {Marshal.GetLastWin32Error()}");

            // Critical for real-time DWM HostBackdrop on a Win32 desktop HWND:
            // extend DWM frame across full client area and enable ACCENT_ENABLE_HOSTBACKDROP (5)
            var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
            int extHr = DwmExtendFrameIntoClientArea(_backdropHwnd, ref margins);

            int disableTrans = 1;
            DwmSetWindowAttribute(_backdropHwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disableTrans, sizeof(int));

            var accent = new AccentPolicy { AccentState = ACCENT_ENABLE_HOSTBACKDROP };
            int accentSz = Marshal.SizeOf<AccentPolicy>();
            IntPtr accentPtr = Marshal.AllocHGlobal(accentSz);
            bool wcaOk;
            try
            {
                Marshal.StructureToPtr(accent, accentPtr, false);
                var wcaData = new WindowCompositionAttributeData
                {
                    Attribute = WCA_ACCENT_POLICY,
                    Data = accentPtr,
                    SizeOfData = accentSz
                };
                wcaOk = SetWindowCompositionAttribute(_backdropHwnd, ref wcaData);
            }
            finally
            {
                Marshal.FreeHGlobal(accentPtr);
            }

            _compositor = new Compositor();
            _target = CreateDesktopWindowTarget(_compositor, _backdropHwnd);
            if (_target == null)
                return (false, "CreateDesktopWindowTarget failed");

            _rootContainer = _compositor.CreateContainerVisual();
            _target.Root = _rootContainer;
            _rootContainer.Opacity = 0f;

            _hostBackdropBrush = _compositor.CreateHostBackdropBrush();
            if (!TryBuildBlurBrush(_compositor, _hostBackdropBrush, _currentBlur, _currentSaturation,
                    out _effectFactory, out _blurBrush, out _canAnimateBlur, out _canAnimateSaturation, out _blurPropName, out string factoryDetail))
                return (false, $"WCA={wcaOk} ExtHr=0x{extHr:X8} | {factoryDetail}");

            return (true, $"WCA_HOSTBACKDROP={wcaOk} ExtHr=0x{extHr:X8} | {factoryDetail}");
        }
        catch (Exception ex)
        {
            return (false, $"Exception: {ex.Message}");
        }
    }

    public void ShowBehind(IntPtr mainHwnd, int xPx, int yPx, int wPx, int hPx)
    {
        if (!IsReady || _backdropHwnd == IntPtr.Zero || mainHwnd == IntPtr.Zero)
            return;

        if (_isShown && xPx == _lastX && yPx == _lastY && wPx == _lastW && hPx == _lastH)
        {
            EnsureZOrderBehind(mainHwnd);
            return;
        }

        _lastX = xPx;
        _lastY = yPx;
        _lastW = wPx;
        _lastH = hPx;

        bool wasShown = _isShown;
        if (_rootContainer != null)
        {
            _rootContainer.Size = new Vector2(wPx, hPx);
            if (!wasShown)
            {
                _rootContainer.StopAnimation("Opacity");
                _rootContainer.Opacity = 0f;
            }
        }

        _isShown = true;
        SetWindowPos(_backdropHwnd, mainHwnd, xPx, yPx, Math.Max(1, wPx), Math.Max(1, hPx), SWP_NOACTIVATE | SWP_SHOWWINDOW);

        if (!wasShown && _rootContainer != null && _compositor != null)
        {
            var fade = _compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f);
            fade.Duration = TimeSpan.FromMilliseconds(140);
            _rootContainer.StartAnimation("Opacity", fade);
        }
    }

    public void EnsureZOrderBehind(IntPtr mainHwnd)
    {
        if (!_isShown || !IsReady || _backdropHwnd == IntPtr.Zero || mainHwnd == IntPtr.Zero)
            return;

        SetWindowPos(_backdropHwnd, mainHwnd, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE);
    }

    public void SyncPills(IReadOnlyList<PillBackdropRect> pills)
    {
        if (!IsReady || _compositor == null || _rootContainer == null || _blurBrush == null)
            return;

        if (PillsEqual(_lastPills, pills))
            return;

        _lastPills = new List<PillBackdropRect>(pills);
        _rootContainer.Children.RemoveAll();
        foreach (var p in pills)
        {
            if (p.W <= 1 || p.H <= 1) continue;

            var visual = _compositor.CreateSpriteVisual();
            visual.Offset = new Vector3(p.X, p.Y, 0);
            visual.Size = new Vector2(p.W, p.H);
            visual.Brush = _blurBrush;

            var geom = _compositor.CreateRoundedRectangleGeometry();
            geom.Size = new Vector2(p.W, p.H);
            float r = MathF.Min(p.CornerRadiusPx, MathF.Min(p.W, p.H) * 0.5f);
            geom.CornerRadius = new Vector2(r, r);
            visual.Clip = _compositor.CreateGeometricClip(geom);

            _rootContainer.Children.InsertAtTop(visual);
        }
    }

    private static bool PillsEqual(IReadOnlyList<PillBackdropRect> a, IReadOnlyList<PillBackdropRect> b)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            var p1 = a[i];
            var p2 = b[i];
            if (MathF.Abs(p1.X - p2.X) > 0.5f ||
                MathF.Abs(p1.Y - p2.Y) > 0.5f ||
                MathF.Abs(p1.W - p2.W) > 0.5f ||
                MathF.Abs(p1.H - p2.H) > 0.5f ||
                MathF.Abs(p1.CornerRadiusPx - p2.CornerRadiusPx) > 0.5f)
            {
                return false;
            }
        }
        return true;
    }

    public bool UpdateEffectParameters(float blurAmount, float saturation)
    {
        blurAmount = Math.Clamp(blurAmount, 0f, 100f);
        saturation = Math.Clamp(saturation, 0f, 3.0f);
        _currentBlur = blurAmount;
        _currentSaturation = saturation;

        if (!IsReady || _blurBrush == null || _compositor == null || _hostBackdropBrush == null || _rootContainer == null)
            return false;

        if (_canAnimateBlur && (_canAnimateSaturation || _blurPropName == "BlurOnly.BlurAmount"))
        {
            try
            {
                _blurBrush.Properties.InsertScalar(_blurPropName, blurAmount);
                if (_canAnimateSaturation)
                    _blurBrush.Properties.InsertScalar("Saturation.Saturation", saturation);
                return true;
            }
            catch
            {
            }
        }

        if (!TryBuildBlurBrush(_compositor, _hostBackdropBrush, blurAmount, saturation,
                out var nextFactory, out var nextBrush, out bool animBlur, out bool animSat, out string propName, out _))
        {
            return false;
        }

        var oldBrush = _blurBrush;
        var oldFactory = _effectFactory;

        _blurBrush = nextBrush;
        _effectFactory = nextFactory;
        _canAnimateBlur = animBlur;
        _canAnimateSaturation = animSat;
        _blurPropName = propName;

        foreach (var child in _rootContainer.Children)
        {
            if (child is SpriteVisual sv)
                sv.Brush = _blurBrush;
        }

        oldBrush?.Dispose();
        oldFactory?.Dispose();
        return true;
    }

    public void Hide()
    {
        _isShown = false;
        if (_rootContainer != null)
        {
            _rootContainer.StopAnimation("Opacity");
            _rootContainer.Opacity = 0f;
        }
        if (_backdropHwnd != IntPtr.Zero)
            ShowWindow(_backdropHwnd, SW_HIDE);
    }

    private static IntPtr CreateBackdropWindow()
    {
        IntPtr hInst = GetModuleHandleW(null);
        if (_atom == 0)
        {
            _wndProcKeepAlive = (hWnd, msg, wParam, lParam) => DefWindowProcW(hWnd, msg, wParam, lParam);
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcKeepAlive),
                hInstance = hInst,
                lpszClassName = "TahoeControlCenter_DwmBackdropHost"
            };
            _atom = RegisterClassExW(ref wc);
        }

        int exStyle = WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOPMOST;
        return CreateWindowExW(
            exStyle,
            "TahoeControlCenter_DwmBackdropHost",
            string.Empty,
            WS_POPUP,
            0, 0, 1, 1,
            IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
    }

    private static DesktopWindowTarget? CreateDesktopWindowTarget(Compositor compositor, IntPtr hwnd)
    {
        IntPtr compPtr = MarshalInspectable<Compositor>.FromManaged(compositor);
        try
        {
            var iid = IID_ICompositorDesktopInterop;
            if (Marshal.QueryInterface(compPtr, in iid, out IntPtr interopPtr) != 0 || interopPtr == IntPtr.Zero)
                return null;

            try
            {
                IntPtr* vtbl = *(IntPtr**)interopPtr;
                var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, out IntPtr, int>)vtbl[3];
                int hr = fn(interopPtr, hwnd, 1, out IntPtr targetPtr);
                if (hr != 0 || targetPtr == IntPtr.Zero)
                    return null;

                try
                {
                    return MarshalInspectable<DesktopWindowTarget>.FromAbi(targetPtr);
                }
                finally
                {
                    Marshal.Release(targetPtr);
                }
            }
            finally
            {
                Marshal.Release(interopPtr);
            }
        }
        finally
        {
            Marshal.Release(compPtr);
        }
    }

    private static bool TryBuildBlurBrush(
        Compositor compositor,
        CompositionBackdropBrush hostBackdrop,
        float blurAmount,
        float saturation,
        out CompositionEffectFactory? factory,
        out CompositionEffectBrush? brush,
        out bool canAnimateBlur,
        out bool canAnimateSaturation,
        out string blurPropName,
        out string detail)
    {
        factory = null;
        brush = null;
        canAnimateBlur = false;
        canAnimateSaturation = false;
        blurPropName = "Blur.BlurAmount";

        // First try Saturation + GaussianBlur with animatable properties
        var srcParam1 = new CompositionEffectSourceParameter("backdrop");
        IntPtr srcParamPtr1 = MarshalInterface<IGraphicsEffectSource>.FromManaged(srcParam1);

        var blurDef = new NativeD2DEffect(
            name: "Blur",
            effectId: CLSID_D2D1GaussianBlur,
            properties: new (string Name, uint Index, uint Mapping, object Value)[]
            {
                ("BlurAmount", 0u, 1u, blurAmount),
                ("Optimization", 1u, 1u, 1u),
                ("BorderMode", 2u, 1u, 1u),
            },
            sources: new[] { srcParamPtr1 });

        var satDef = new NativeD2DEffect(
            name: "Saturation",
            effectId: CLSID_D2D1Saturation,
            properties: new (string Name, uint Index, uint Mapping, object Value)[]
            {
                ("Saturation", 0u, 1u, saturation)
            },
            sources: new[] { blurDef.GetSourcePointerAddRef() });

        try
        {
            var effect = MarshalInterface<IGraphicsEffect>.FromAbi(satDef.GetEffectPointerAddRef());
            try
            {
                factory = compositor.CreateEffectFactory(effect, new[] { "Blur.BlurAmount", "Saturation.Saturation" });
                if (factory.LoadStatus == CompositionEffectFactoryLoadStatus.Success ||
                    factory.LoadStatus == CompositionEffectFactoryLoadStatus.Pending)
                {
                    brush = factory.CreateBrush();
                    brush.SetSourceParameter("backdrop", hostBackdrop);
                    canAnimateBlur = true;
                    canAnimateSaturation = true;
                    blurPropName = "Blur.BlurAmount";
                    detail = $"Graph=Blur+Sat(Anim) Status={factory.LoadStatus} Err={factory.ExtendedError?.Message ?? "none"}";
                    return true;
                }
                factory.Dispose();
                factory = null;
            }
            catch
            {
                factory?.Dispose();
                factory = null;
            }

            factory = compositor.CreateEffectFactory(effect);
            if (factory.LoadStatus == CompositionEffectFactoryLoadStatus.Success ||
                factory.LoadStatus == CompositionEffectFactoryLoadStatus.Pending)
            {
                brush = factory.CreateBrush();
                brush.SetSourceParameter("backdrop", hostBackdrop);
                detail = $"Graph=Blur+Sat Status={factory.LoadStatus} Err={factory.ExtendedError?.Message ?? "none"}";
                return true;
            }
            string firstErr = $"Graph=Blur+Sat Status={factory.LoadStatus} Err={factory.ExtendedError?.Message ?? "none"}";
            factory.Dispose();
            factory = null;

            // Fallback to pure GaussianBlur if Saturation caused rejection
            var srcParam2 = new CompositionEffectSourceParameter("backdrop");
            IntPtr srcParamPtr2 = MarshalInterface<IGraphicsEffectSource>.FromManaged(srcParam2);
            var blurOnly = new NativeD2DEffect(
                name: "BlurOnly",
                effectId: CLSID_D2D1GaussianBlur,
                properties: new (string Name, uint Index, uint Mapping, object Value)[]
                {
                    ("BlurAmount", 0u, 1u, blurAmount),
                    ("Optimization", 1u, 1u, 1u),
                    ("BorderMode", 2u, 1u, 1u),
                },
                sources: new[] { srcParamPtr2 });
            try
            {
                var eff2 = MarshalInterface<IGraphicsEffect>.FromAbi(blurOnly.GetEffectPointerAddRef());
                try
                {
                    factory = compositor.CreateEffectFactory(eff2, new[] { "BlurOnly.BlurAmount" });
                    if (factory.LoadStatus == CompositionEffectFactoryLoadStatus.Success ||
                        factory.LoadStatus == CompositionEffectFactoryLoadStatus.Pending)
                    {
                        brush = factory.CreateBrush();
                        brush.SetSourceParameter("backdrop", hostBackdrop);
                        canAnimateBlur = true;
                        canAnimateSaturation = false;
                        blurPropName = "BlurOnly.BlurAmount";
                        detail = $"Graph=BlurOnly(Anim) Status={factory.LoadStatus} (prev: {firstErr})";
                        return true;
                    }
                    factory.Dispose();
                    factory = null;
                }
                catch
                {
                    factory?.Dispose();
                    factory = null;
                }

                factory = compositor.CreateEffectFactory(eff2);
                if (factory.LoadStatus == CompositionEffectFactoryLoadStatus.Success ||
                    factory.LoadStatus == CompositionEffectFactoryLoadStatus.Pending)
                {
                    brush = factory.CreateBrush();
                    brush.SetSourceParameter("backdrop", hostBackdrop);
                    blurPropName = "BlurOnly.BlurAmount";
                    detail = $"Graph=BlurOnly Status={factory.LoadStatus} (prev: {firstErr})";
                    return true;
                }
                detail = $"{firstErr}; BlurOnly Status={factory.LoadStatus} Err={factory.ExtendedError?.Message ?? "none"}";
                return false;
            }
            finally
            {
                Marshal.Release(srcParamPtr2);
                blurOnly.ReleaseSelf();
            }
        }
        catch (Exception ex)
        {
            detail = $"CreateEffectFactory exception: {ex.Message}";
            return false;
        }
        finally
        {
            Marshal.Release(srcParamPtr1);
            satDef.ReleaseSelf();
            blurDef.ReleaseSelf();
        }
    }

    private sealed class NativeD2DEffect
    {
        private static readonly IntPtr* Vtbl0;
        private static readonly IntPtr* Vtbl1;
        private static readonly IntPtr* Vtbl2;
        private static readonly List<Delegate> KeepAlive = new();

        private delegate int QiDel(IntPtr thisPtr, Guid* riid, IntPtr* ppv);
        private delegate uint AddRefDel(IntPtr thisPtr);
        private delegate uint ReleaseDel(IntPtr thisPtr);
        private delegate int GetIidsDel(IntPtr thisPtr, uint* count, IntPtr* iids);
        private delegate int GetNameDel(IntPtr thisPtr, IntPtr* className);
        private delegate int GetTrustDel(IntPtr thisPtr, int* trust);
        private delegate int GetEffectNameDel(IntPtr thisPtr, IntPtr* name);
        private delegate int PutEffectNameDel(IntPtr thisPtr, IntPtr name);
        private delegate int GetEffectIdDel(IntPtr thisPtr, Guid* id);
        private delegate int GetNamedPropDel(IntPtr thisPtr, IntPtr namePtr, uint* index, uint* mapping);
        private delegate int GetPropCountDel(IntPtr thisPtr, uint* count);
        private delegate int GetPropDel(IntPtr thisPtr, uint index, IntPtr* propVal);
        private delegate int GetSourceDel(IntPtr thisPtr, uint index, IntPtr* source);
        private delegate int GetSourceCountDel(IntPtr thisPtr, uint* count);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeObj
        {
            public IntPtr VtblInspectable;
            public IntPtr VtblEffect;
            public IntPtr VtblInterop;
            public int RefCount;
            public IntPtr ManagedHandle;
        }

        static NativeD2DEffect()
        {
            IntPtr Reg(Delegate d) { KeepAlive.Add(d); return Marshal.GetFunctionPointerForDelegate(d); }

            IntPtr qi0 = Reg(new QiDel(QueryInterfaceFromVtbl0));
            IntPtr ar0 = Reg(new AddRefDel(AddRefFromVtbl0));
            IntPtr rl0 = Reg(new ReleaseDel(ReleaseFromVtbl0));

            IntPtr qi1 = Reg(new QiDel(QueryInterfaceFromVtbl1));
            IntPtr ar1 = Reg(new AddRefDel(AddRefFromVtbl1));
            IntPtr rl1 = Reg(new ReleaseDel(ReleaseFromVtbl1));

            IntPtr qi2 = Reg(new QiDel(QueryInterfaceFromVtbl2));
            IntPtr ar2 = Reg(new AddRefDel(AddRefFromVtbl2));
            IntPtr rl2 = Reg(new ReleaseDel(ReleaseFromVtbl2));

            IntPtr getIids = Reg(new GetIidsDel(GetIids));
            IntPtr getCls = Reg(new GetNameDel(GetRuntimeClassName));
            IntPtr getTrust = Reg(new GetTrustDel(GetTrustLevel));
            IntPtr getName = Reg(new GetEffectNameDel(GetEffectName));
            IntPtr putName = Reg(new PutEffectNameDel(PutEffectName));

            IntPtr getId = Reg(new GetEffectIdDel(GetEffectId));
            IntPtr getNamed = Reg(new GetNamedPropDel(GetNamedPropertyMapping));
            IntPtr getPCount = Reg(new GetPropCountDel(GetPropertyCount));
            IntPtr getProp = Reg(new GetPropDel(GetProperty));
            IntPtr getSrc = Reg(new GetSourceDel(GetSource));
            IntPtr getSCount = Reg(new GetSourceCountDel(GetSourceCount));

            Vtbl0 = (IntPtr*)NativeMemory.Alloc(6, (nuint)sizeof(IntPtr));
            Vtbl0[0] = qi0; Vtbl0[1] = ar0; Vtbl0[2] = rl0;
            Vtbl0[3] = getIids; Vtbl0[4] = getCls; Vtbl0[5] = getTrust;

            Vtbl1 = (IntPtr*)NativeMemory.Alloc(8, (nuint)sizeof(IntPtr));
            Vtbl1[0] = qi1; Vtbl1[1] = ar1; Vtbl1[2] = rl1;
            Vtbl1[3] = getIids; Vtbl1[4] = getCls; Vtbl1[5] = getTrust;
            Vtbl1[6] = getName; Vtbl1[7] = putName;

            Vtbl2 = (IntPtr*)NativeMemory.Alloc(9, (nuint)sizeof(IntPtr));
            Vtbl2[0] = qi2; Vtbl2[1] = ar2; Vtbl2[2] = rl2;
            Vtbl2[3] = getId; Vtbl2[4] = getNamed; Vtbl2[5] = getPCount;
            Vtbl2[6] = getProp; Vtbl2[7] = getSrc; Vtbl2[8] = getSCount;
        }

        private string _name;
        private readonly Guid _effectId;
        private readonly (string Name, uint Index, uint Mapping, object Value)[] _props;
        private readonly IntPtr[] _sources;
        private readonly NativeObj* _native;
        private GCHandle _handle;

        public NativeD2DEffect(
            string name,
            Guid effectId,
            (string Name, uint Index, uint Mapping, object Value)[] properties,
            IntPtr[] sources)
        {
            _name = name;
            _effectId = effectId;
            _props = properties;
            _sources = sources;
            _handle = GCHandle.Alloc(this);
            _native = (NativeObj*)NativeMemory.AllocZeroed((nuint)sizeof(NativeObj));
            _native->VtblInspectable = (IntPtr)Vtbl0;
            _native->VtblEffect = (IntPtr)Vtbl1;
            _native->VtblInterop = (IntPtr)Vtbl2;
            _native->RefCount = 1;
            _native->ManagedHandle = GCHandle.ToIntPtr(_handle);
        }

        public IntPtr GetEffectPointerAddRef()
        {
            AddRefCore(_native);
            return (IntPtr)(&_native->VtblEffect);
        }

        public IntPtr GetSourcePointerAddRef()
        {
            AddRefCore(_native);
            return (IntPtr)(&_native->VtblInspectable);
        }

        public void ReleaseSelf()
        {
            ReleaseCore(_native);
        }

        private static NativeD2DEffect? FromObj(NativeObj* obj) =>
            obj->ManagedHandle != IntPtr.Zero ? GCHandle.FromIntPtr(obj->ManagedHandle).Target as NativeD2DEffect : null;

        private static uint AddRefCore(NativeObj* obj) => (uint)System.Threading.Interlocked.Increment(ref obj->RefCount);

        private static uint ReleaseCore(NativeObj* obj)
        {
            int next = System.Threading.Interlocked.Decrement(ref obj->RefCount);
            if (next == 0)
            {
                var inst = FromObj(obj);
                if (inst != null)
                {
                    foreach (var s in inst._sources)
                        if (s != IntPtr.Zero) Marshal.Release(s);
                    if (inst._handle.IsAllocated) inst._handle.Free();
                }
                obj->ManagedHandle = IntPtr.Zero;
                NativeMemory.Free(obj);
            }
            return (uint)Math.Max(0, next);
        }

        private static int QueryInterfaceCore(NativeObj* obj, Guid* riid, IntPtr* ppv)
        {
            Guid g = *riid;
            if (g == IID_IUnknown || g == IID_IInspectable || g == IID_IGraphicsEffectSource)
            {
                *ppv = (IntPtr)(&obj->VtblInspectable);
                AddRefCore(obj);
                return 0;
            }
            if (g == IID_IGraphicsEffect)
            {
                *ppv = (IntPtr)(&obj->VtblEffect);
                AddRefCore(obj);
                return 0;
            }
            if (g == IID_IGraphicsEffectD2D1Interop)
            {
                *ppv = (IntPtr)(&obj->VtblInterop);
                AddRefCore(obj);
                return 0;
            }
            *ppv = IntPtr.Zero;
            return unchecked((int)0x80004002);
        }

        private static int QueryInterfaceFromVtbl0(IntPtr p, Guid* r, IntPtr* ppv) => QueryInterfaceCore((NativeObj*)p, r, ppv);
        private static uint AddRefFromVtbl0(IntPtr p) => AddRefCore((NativeObj*)p);
        private static uint ReleaseFromVtbl0(IntPtr p) => ReleaseCore((NativeObj*)p);

        private static int QueryInterfaceFromVtbl1(IntPtr p, Guid* r, IntPtr* ppv) => QueryInterfaceCore((NativeObj*)(p - sizeof(IntPtr)), r, ppv);
        private static uint AddRefFromVtbl1(IntPtr p) => AddRefCore((NativeObj*)(p - sizeof(IntPtr)));
        private static uint ReleaseFromVtbl1(IntPtr p) => ReleaseCore((NativeObj*)(p - sizeof(IntPtr)));

        private static int QueryInterfaceFromVtbl2(IntPtr p, Guid* r, IntPtr* ppv) => QueryInterfaceCore((NativeObj*)(p - 2 * sizeof(IntPtr)), r, ppv);
        private static uint AddRefFromVtbl2(IntPtr p) => AddRefCore((NativeObj*)(p - 2 * sizeof(IntPtr)));
        private static uint ReleaseFromVtbl2(IntPtr p) => ReleaseCore((NativeObj*)(p - 2 * sizeof(IntPtr)));

        private static int GetIids(IntPtr p, uint* count, IntPtr* iids) { *count = 0; *iids = IntPtr.Zero; return 0; }
        private static int GetRuntimeClassName(IntPtr p, IntPtr* name) => WindowsCreateString("Windows.Graphics.Effects.IGraphicsEffect", 40, out *name);
        private static int GetTrustLevel(IntPtr p, int* trust) { *trust = 0; return 0; }

        private static int GetEffectName(IntPtr p, IntPtr* name)
        {
            var inst = FromObj((NativeObj*)(p - sizeof(IntPtr)));
            string s = inst?._name ?? string.Empty;
            return WindowsCreateString(s, (uint)s.Length, out *name);
        }

        private static int PutEffectName(IntPtr p, IntPtr name)
        {
            var inst = FromObj((NativeObj*)(p - sizeof(IntPtr)));
            if (inst != null)
                inst._name = MarshalString.FromAbi(name);
            return 0;
        }

        private static int GetEffectId(IntPtr p, Guid* id)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            *id = inst != null ? inst._effectId : Guid.Empty;
            return 0;
        }

        private static int GetNamedPropertyMapping(IntPtr p, IntPtr namePtr, uint* index, uint* mapping)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            string? propName = Marshal.PtrToStringUni(namePtr);
            if (inst != null && propName != null)
            {
                foreach (var pr in inst._props)
                {
                    if (string.Equals(pr.Name, propName, StringComparison.OrdinalIgnoreCase))
                    {
                        *index = pr.Index;
                        *mapping = pr.Mapping;
                        return 0;
                    }
                }
            }
            return unchecked((int)0x80070057);
        }

        private static int GetPropertyCount(IntPtr p, uint* count)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            *count = (uint)(inst?._props.Length ?? 0);
            return 0;
        }

        private static int GetProperty(IntPtr p, uint index, IntPtr* propVal)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            if (inst == null || index >= inst._props.Length)
            {
                *propVal = IntPtr.Zero;
                return unchecked((int)0x80070057);
            }
            object val = inst._props[index].Value switch
            {
                float f => PropertyValue.CreateSingle(f),
                uint u => PropertyValue.CreateUInt32(u),
                int i => PropertyValue.CreateInt32(i),
                _ => PropertyValue.CreateSingle(0f)
            };
            IntPtr insp = MarshalInspectable<object>.FromManaged(val);
            try
            {
                var iid = IID_IPropertyValue;
                int hr = Marshal.QueryInterface(insp, in iid, out IntPtr pv);
                *propVal = pv;
                return hr;
            }
            finally
            {
                Marshal.Release(insp);
            }
        }

        private static int GetSource(IntPtr p, uint index, IntPtr* source)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            if (inst == null || index >= inst._sources.Length)
            {
                *source = IntPtr.Zero;
                return unchecked((int)0x80070057);
            }
            IntPtr s = inst._sources[index];
            Marshal.AddRef(s);
            *source = s;
            return 0;
        }

        private static int GetSourceCount(IntPtr p, uint* count)
        {
            var inst = FromObj((NativeObj*)(p - 2 * sizeof(IntPtr)));
            *count = (uint)(inst?._sources.Length ?? 0);
            return 0;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _rootContainer?.Children.RemoveAll(); } catch { }
        try { _blurBrush?.Dispose(); } catch { }
        try { _effectFactory?.Dispose(); } catch { }
        try { _hostBackdropBrush?.Dispose(); } catch { }
        try { _rootContainer?.Dispose(); } catch { }
        try { _target?.Dispose(); } catch { }
        try { _compositor?.Dispose(); } catch { }

        if (_backdropHwnd != IntPtr.Zero)
        {
            DestroyWindow(_backdropHwnd);
            _backdropHwnd = IntPtr.Zero;
        }

        if (_dispatcherQueueController != IntPtr.Zero)
        {
            Marshal.Release(_dispatcherQueueController);
            _dispatcherQueueController = IntPtr.Zero;
        }
    }
}
