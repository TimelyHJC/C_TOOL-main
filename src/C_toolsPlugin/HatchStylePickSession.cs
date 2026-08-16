using System;
using System.Windows.Threading;

namespace C_toolsPlugin;

/// <summary>从面板发起「拾取填充样式」到 <see cref="HatchStylePickCommand"/> 完成之间的上下文。</summary>
internal static class HatchStylePickSession
{
    private static readonly object Sync = new();

    private static Dispatcher? _dispatcher;
    private static Action<HatchStyleSnapshot>? _applySnapshot;
    private static Action? _restorePanel;

    internal static void Begin(Dispatcher uiDispatcher, Action<HatchStyleSnapshot> applySnapshot, Action restorePanel)
    {
        lock (Sync)
        {
            _dispatcher = uiDispatcher;
            _applySnapshot = applySnapshot;
            _restorePanel = restorePanel;
        }
    }

    internal static void Begin(CommandCatalogRow row, Dispatcher uiDispatcher, FloatingPanelWindow owner)
    {
        Begin(
            uiDispatcher,
            snap =>
            {
                row.LayerRunDimensionWhenNoSelection = false;
                row.LayerHatchStyleJson = snap.ToJson();
                row.IsUserModified = true;
            },
            owner.ShowAfterHatchStylePick);
    }

    internal static bool HasPendingContext()
    {
        lock (Sync)
            return _applySnapshot != null;
    }

    internal static void Complete(HatchStyleSnapshot snap)
    {
        Action<HatchStyleSnapshot>? apply;
        Action? restore;
        Dispatcher? dispatcher;
        lock (Sync)
        {
            apply = _applySnapshot;
            restore = _restorePanel;
            dispatcher = _dispatcher;
            ClearCore();
        }

        if (apply == null || dispatcher == null)
            return;

        _ = dispatcher.BeginInvoke(() =>
        {
            apply(snap);
            restore?.Invoke();
        });
    }

    /// <summary>取消拾取或失败时重新显示配置窗口。</summary>
    internal static void RestorePanelIfHidden()
    {
        Action? restore;
        Dispatcher? dispatcher;
        lock (Sync)
        {
            restore = _restorePanel;
            dispatcher = _dispatcher;
            ClearCore();
        }

        if (restore == null || dispatcher == null)
            return;
        _ = dispatcher.BeginInvoke(restore);
    }

    internal static void Clear()
    {
        lock (Sync)
            ClearCore();
    }

    private static void ClearCore()
    {
        _dispatcher = null;
        _applySnapshot = null;
        _restorePanel = null;
    }
}
