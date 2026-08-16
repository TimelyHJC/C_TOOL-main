using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using AcAp = Autodesk.AutoCAD.ApplicationServices.Application;
using Path = System.Windows.Shapes.Path;

namespace C_toolsPlugin
{
    public partial class IntegratedPanelWindow : Window, IModelessWindowPlacement, IModelessWindowHostAware
    {
        public string PlacementKey => "C_TOOL_IntegratedPanel";

        // ===== 数据模型 =====
        private class CmdItem { public string a = ""; public string c = ""; public string d = ""; }
        private class CmdGroup { public string cat = ""; public List<CmdItem> items = new(); }
        private class LayerRow
        {
            public string Key = "";
            public string Name = "";
            public string Color = "";
            public string Linetype = "";
            public string LineWeight = "";
            public string Desc = "";
            public string HatchStyleJson = "";
            public bool Dim;
            public bool Fill;
        }
        private sealed class LayerEditorState
        {
            public string OriginalText = "";
            public Action<string>? Apply;
        }
        private class Scheme
        {
            public string name = "";
            public string displayName = "";
            public Dictionary<string, string> base_ = new();
            public string plotStyle = "C_tool.ctb";
            public bool autosaveEnabled; public int autosaveInterval = 10; public bool autosaveBackup = true;
            public List<LayerRow> layers = new();
        }
        private class PanelState
        {
            public string SelectedScheme = "";
            public List<Scheme> Schemes = new();
        }
        private sealed class UpdateManifestInfo
        {
            public string Version { get; set; } = "";
            public string Cad { get; set; } = "";
            public string BundleName { get; set; } = "";
            public string BundleZipUrl { get; set; } = "";
            public string SetupUrl { get; set; } = "";
            public string ReleaseNotes { get; set; } = "";
            public string PublishedAtUtc { get; set; } = "";
        }
        private class LogEntry { public string time = ""; public string cmd = ""; public string result = ""; public string cost = ""; }

        // ===== 状态 =====
        private readonly List<CmdGroup> _catalog = new();
        private readonly List<Scheme> _schemes = new();
        private Scheme _scheme = new();
        private string _query = "";
        private bool _dark = true;
        private readonly Dictionary<string, string> _aliases = new();
        private readonly Dictionary<string, string> _descs = new();
        private readonly List<LogEntry> _log = new();
        private int _statCommands, _statPlots, _statItems; private double _statAvg;
        private bool _allCatsExpanded = true;
        private bool _syncingAllCatsToggle;

        private readonly DispatcherTimer _searchDebounce;
        private readonly DispatcherTimer _toastTimer;
        private CancellationTokenSource? _updateCancellation;
        private bool _saveClosingInProgress;
        private readonly List<(Path chev, StackPanel body)> _catToggles = new();
        private readonly Dictionary<string, TextBox> _baseFieldInputs = new();
        private static readonly BooleanToVisibilityConverter BoolToVisibilityConverter = new();
        private static readonly HttpClient UpdateHttpClient = new() { Timeout = TimeSpan.FromSeconds(20) };
        private static readonly JsonSerializerOptions PanelStateJsonOptions = new()
        {
            WriteIndented = true,
            IncludeFields = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        private const string UpdateManifestEnvironmentVariable = "C_TOOL_UPDATE_MANIFEST_URL";
        private const string PreviewManifestEnvironmentVariable = "C_TOOL_UPDATE_PREVIEW_MANIFEST_URL";
        private const string DefaultUpdateManifestUrl = "https://github.com/TimelyHJC/C_TOOL-main/releases/latest/download/latest.json";

        // 图标 path data
        private const string ChevronData = "M9,18 L15,12 L9,6";
        private const string EmptyData = "M11,3 A8,8 0 1 0 11,19 A8,8 0 1 0 11,3 Z M21,21 L16.7,16.7";
        private const string MoonData = "M21,12.79 A9,9 0 1 1 11.21,3 A7,7 0 0 0 21,12.79 Z";
        private const string SunData = "M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 Z M12,2 L12,4 M12,20 L12,22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M2,12 L4,12 M20,12 L22,12 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9";

        // 主题调色板
        private static readonly Dictionary<string, string> DarkPalette = new()
        {
            {"BgStage","#0D1117"},{"BgApp","#16191F"},{"BgPanel","#262C38"},{"BgSurface","#262C38"},
            {"BgSurface2","#2D333B"},{"BgElevated","#30363D"},{"BgHover","#222731"},{"Border","#21262D"},
            {"BorderStrong","#30363D"},{"Text1","#E6E8EA"},{"Text2","#C9D1D9"},{"Text3","#8B949E"},
            {"Accent","#58A6FF"},{"AccentHover","#79B8FF"},{"AccentPress","#1E77B4"},{"AccentSoft","#2A3B5A"},
            {"AccentText","#79B8FF"},{"Success","#3FB950"},{"Warning","#D29922"},{"Error","#F85149"},
            {"BadgeOkBg","#15803D"},{"White","#FFFFFF"}
        };
        private static readonly Dictionary<string, string> LightPalette = new()
        {
            {"BgStage","#d9dde1"},{"BgApp","#f3f3f3"},{"BgPanel","#ffffff"},{"BgSurface","#ffffff"},
            {"BgSurface2","#f1f1f1"},{"BgElevated","#ffffff"},{"BgHover","#eef1f4"},{"Border","#d6d6d6"},
            {"BorderStrong","#bcbcbc"},{"Text1","#1c1c1c"},{"Text2","#464646"},{"Text3","#767676"},
            {"Accent","#b45309"},{"AccentHover","#d97706"},{"AccentPress","#92400e"},{"AccentSoft","#f0e6d8"},
            {"AccentText","#b45309"},{"Success","#3c8c1e"},{"Warning","#b5780a"},{"Error","#c62828"},
            {"BadgeOkBg","#3c8c1e"},{"White","#FFFFFF"}
        };

        public IntegratedPanelWindow()
        {
            InitializeComponent();
            SetLogoSources();
            var args = Environment.GetCommandLineArgs();
            _dark = !args.Contains("--light");
            ApplyTheme(_dark);

            _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _searchDebounce.Tick += (_, _) => { _searchDebounce.Stop(); _query = CmdSearch.Text.Trim(); RenderCommands(); };
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; };

            LoadData();
            WireEvents();
            ApplyLatest();
            ApplyScheme();
            RenderCommands();
            RenderData();
            SwitchView("commands");
            Closing += Window_Closing;

            Loaded += (_, _) =>
            {
                if (!args.Contains("--shot")) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        Root.Measure(new Size(ActualWidth, ActualHeight));
                        Root.Arrange(new Rect(0, 0, ActualWidth, ActualHeight));
                        var rtb = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(Root);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(rtb));
                        using (var fs = File.Create(@"C:\C_tool\frontend\wpf\panel-preview.png"))
                            enc.Save(fs);
                    }
                    catch (Exception ex) { File.WriteAllText(@"C:\C_tool\frontend\wpf\shot-err.txt", ex.ToString()); }
                    Close();
                }), DispatcherPriority.Background);
            };
        }

        // ===== 数据加载（嵌入 commands.json / schemes.json / latest.json） =====
        private void LoadData()
        {
            if (TryLoadPanelJsonData())
            {
                AugmentCatalogWithKnownCommands();
                LoadPersistedPanelState();
                LoadPersistedCommandEdits();
                OverlayPersistedLayerShortcuts();
                PopulateSchemeSelect();
                return;
            }

            _catalog.Add(new CmdGroup { cat = "ctool插件命令", items = new()
            {
                I("CCT","C_TOOL","打开 C_TOOL 集成面板（主 UI 入口）"),
                I("YY","V_YYY","系统配置"),
                I("F_APPLY","F_APPLY","应用当前 active 初始化文件到当前图纸"),
                I("F_SCHEME","F_SCHEME","列出现有变体，选号激活"),
                I("F_SCHEME_LAST","F_SCHEME_LAST","应用上次方案（来回切换）"),
                I("DK","F_DK","折空符号"),
                I("SW","F_SW","锁定布局视口"),
                I("FW","F_FW","解锁布局视口"),
                I("GV","F_GV","显示布局视口比例"),
                I("VW","F_VW","创建布局视口"),
                I("D","F_DD","图层显示切换"),
                I("XG","F_XG","线型切换"),
                I("DE","F_DE","标注比例"),
                I("CAR","F_CAR","封闭面积"),
                I("AD","F_AD","文字递增复制"),
                I("CV","F_CV","连续复制"),
                I("ZZ","F_ZZ","矩形框内居中"),
                I("JX","F_JX","矩形合并"),
                I("AQ","F_AQ","切换到纸空间"),
                I("RF","F_RF","原地镜像"),
                I("SSR","F_SSR","旋转 180 度"),
                I("SS","F_SS","水平构造线"),
                I("XX","F_XX","垂直构造线"),
                I("WB","F_WB","对象后置"),
                I("SB","F_SB","对象前置"),
                I("HB","F_HB","生成填充边界"),
                I("JT","F_JT","快速箭头"),
                I("SQT","F_SQT","快速墙体"),
                I("WCC","F_WCC","墙面完成面"),
                I("YYY","F_YYY","打开标注样式设置"),
                I("AA","V_AAA","图块库"),
                I("QL","F_QL","图块列表（桥接命令）"),
                I("BB","V_BBB","设备清单"),
                I("ZSX","F_zsx","文字转属性"),
                I("AB","F_AB","创建设备块"),
                I("BV","F_BV","同步块属性"),
                I("DD","V_DDD","文字标注面板"),
                I("DA","F_DA","对齐标注"),
                I("DC","F_DC","线性标注"),
                I("DF","F_DF","标注文字避让"),
                I("DV","F_DV","合并尺寸"),
                I("DQQ","F_DQQ","外包总尺寸"),
                I("DDE","F_DDE","编辑标注脚"),
                I("ED","F_ED","文字快改"),
                I("TTM","F_TTM","单行文字转多行文字"),
                I("DDC","F_DDC","文字转引线"),
                I("AT","F_AT","匹配文字"),
                I("TM","F_TM","文字居中"),
                I("DS","F_DS","上下快调"),
                I("DZ","F_DZ","左右快调"),
                I("QQ","V_QQQ","批量打印"),
            }});
            _catalog.Add(new CmdGroup { cat = "cad自带命令", items = new() { I("DSA","DIMSTYLE","标注样式（原生 CAD 命令别名）") } });
            _catalog.Add(new CmdGroup { cat = "other插件命令", items = new()
            {
                I("QLL","QLL","图块库桥接命令（QlPlugin 直接注册）"),
                I("KKK","KKK","图块库桥接命令（QlPlugin 直接注册）"),
            }});

            AugmentCatalogWithKnownCommands();

            _schemes.Add(new Scheme { name="初始化文件", displayName="默认",
                base_ = {{"dimStyleName","Standard"},{"dimStyleGroupPrefix",""},{"mLeaderStyleName","Standard"},{"textStyleName",""}},
                plotStyle="C_tool.ctb", autosaveEnabled=false, autosaveInterval=10, autosaveBackup=true, layers=new() });
            _schemes.Add(new Scheme { name="初始化文件_建筑", displayName="建筑",
                base_ = {{"dimStyleName","建筑标注"},{"dimStyleGroupPrefix",""},{"mLeaderStyleName","建筑引线"},{"textStyleName","仿宋"}},
                plotStyle="C_tool.ctb", autosaveEnabled=false, autosaveInterval=10, autosaveBackup=true,
                layers=new() {
                    L("A1","A-WALL","1","墙体"), L("A2","A-AXIS","2","轴网"), L("A3","A-DOOR","3","门窗"),
                    L("A4","A-WIND","4","窗"), L("A5","A-TEXT","7","文字标注"),
                } });
            _schemes.Add(new Scheme { name="初始化文件_给排水", displayName="给排水",
                base_ = {{"dimStyleName","给排水标注"},{"dimStyleGroupPrefix",""},{"mLeaderStyleName","给排水引线"},{"textStyleName",""}},
                plotStyle="C_tool.ctb", autosaveEnabled=false, autosaveInterval=10, autosaveBackup=true,
                layers=new() {
                    L("P1","W-SUP","5","给水管"), L("P2","W-DRW","4","排水管"), L("P3","W-FIX","2","卫生器具"), L("P4","W-TEXT","7","标注文字"),
                } });
            _scheme = _schemes[0];

            // 演示数据（让数据视图有内容）
            _log.Add(new LogEntry{time="09:12",cmd="CCT",result="完成",cost="0.3s"});
            _log.Add(new LogEntry{time="09:15",cmd="F_DD",result="完成",cost="0.2s"});
            _log.Add(new LogEntry{time="09:18",cmd="V_QQQ",result="完成",cost="1.8s"});
            _log.Add(new LogEntry{time="09:20",cmd="F_DA",result="完成",cost="0.4s"});
            _log.Add(new LogEntry{time="09:22",cmd="F_DK",result="完成",cost="0.1s"});
            _statCommands=5; _statPlots=1; _statItems=120; _statAvg=0.6;

            LoadPersistedPanelState();
            LoadPersistedCommandEdits();
            OverlayPersistedLayerShortcuts();
            PopulateSchemeSelect();
        }

        private bool TryLoadPanelJsonData()
        {
            try
            {
                var commandsPath = FindPanelDataFile("commands.json");
                var schemesPath = FindPanelDataFile("schemes.json");
                if (commandsPath == null || schemesPath == null)
                    return false;

                LoadCommandsJson(commandsPath);
                LoadSchemesJson(schemesPath);
                if (_catalog.Count == 0 || _schemes.Count == 0)
                    return false;

                SeedDemoData();
                return true;
            }
            catch
            {
                _catalog.Clear();
                _schemes.Clear();
                _log.Clear();
                return false;
            }
        }

        private static string FindPanelDataFile(string fileName)
        {
            var starts = new[]
            {
                AppContext.BaseDirectory,
                Environment.CurrentDirectory
            };

            foreach (var start in starts)
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    var candidates = new[]
                    {
                        System.IO.Path.Combine(dir.FullName, "panel", "data", fileName),
                        System.IO.Path.Combine(dir.FullName, "frontend", "panel", "data", fileName),
                        System.IO.Path.Combine(dir.FullName, "..", "panel", "data", fileName)
                    };

                    foreach (var candidate in candidates)
                    {
                        var full = System.IO.Path.GetFullPath(candidate);
                        if (File.Exists(full))
                            return full;
                    }

                    dir = dir.Parent;
                }
            }

            return null;
        }

        private void LoadCommandsJson(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("catalog", out var catalog) ||
                catalog.ValueKind != JsonValueKind.Array)
                return;

            foreach (var groupElement in catalog.EnumerateArray())
            {
                var group = new CmdGroup
                {
                    cat = ReadString(groupElement, "cat"),
                    items = new List<CmdItem>()
                };

                if (groupElement.TryGetProperty("items", out var items) &&
                    items.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in items.EnumerateArray())
                    {
                        group.items.Add(I(
                            ReadString(item, "a"),
                            ReadString(item, "c"),
                            ReadString(item, "d")));
                    }
                }

                if (group.items.Count > 0)
                    _catalog.Add(group);
            }
        }

        private void AugmentCatalogWithKnownCommands()
        {
            AppendKnownCadNativeCommands();
            AppendKnownExternalPluginCommands();
        }

        private void AppendKnownCadNativeCommands()
        {
            var group = EnsureCatalogGroup("cad自带命令");
            AppendKnownCommands(
                group,
                AcadNativeCommandDescriptions.CommandNames,
                static cmd => AcadNativeCommandDescriptions.TryGet(cmd, out var description) ? description : "");
        }

        private void AppendKnownExternalPluginCommands()
        {
            var group = EnsureCatalogGroup("other插件命令");
            AppendKnownCommands(
                group,
                ExternalPluginCommandDescriptions.CommandNames,
                static cmd => ExternalPluginCommandDescriptions.TryGet(cmd, out var description) ? description : "");
        }

        private void AppendKnownCommands(CmdGroup group, IEnumerable<string> commandNames, Func<string, string> descriptionFactory)
        {
            var existingCommands = new HashSet<string>(
                _catalog.SelectMany(static g => g.items)
                    .Select(static item => CadPgpMerge.NormalizeTarget(item.c))
                    .Where(static cmd => cmd.Length > 0),
                StringComparer.OrdinalIgnoreCase);

            foreach (var commandName in commandNames.OrderBy(static name => name, StringComparer.OrdinalIgnoreCase))
            {
                var command = CadPgpMerge.NormalizeTarget(commandName);
                if (command.Length == 0 || !existingCommands.Add(command))
                    continue;

                group.items.Add(I(command, command, descriptionFactory(command)));
            }
        }

        private CmdGroup EnsureCatalogGroup(string groupName)
        {
            var group = _catalog.FirstOrDefault(g => string.Equals(g.cat, groupName, StringComparison.Ordinal));
            if (group != null)
                return group;

            group = new CmdGroup { cat = groupName, items = new List<CmdItem>() };
            _catalog.Add(group);
            return group;
        }

        private void LoadSchemesJson(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("schemes", out var schemes) ||
                schemes.ValueKind != JsonValueKind.Array)
                return;

            foreach (var schemeElement in schemes.EnumerateArray())
            {
                var scheme = new Scheme
                {
                    name = ReadString(schemeElement, "name"),
                    displayName = ReadString(schemeElement, "displayName")
                };
                if (string.IsNullOrWhiteSpace(scheme.displayName))
                    scheme.displayName = scheme.name;

                if (schemeElement.TryGetProperty("base", out var baseElement) &&
                    baseElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in baseElement.EnumerateObject())
                        scheme.base_[prop.Name] = prop.Value.GetString() ?? "";
                }

                if (schemeElement.TryGetProperty("plot", out var plotElement) &&
                    plotElement.ValueKind == JsonValueKind.Object)
                {
                    scheme.plotStyle = ReadString(plotElement, "plotStyle", "C_tool.ctb");
                }

                if (schemeElement.TryGetProperty("autosave", out var autosaveElement) &&
                    autosaveElement.ValueKind == JsonValueKind.Object)
                {
                    scheme.autosaveEnabled = ReadBool(autosaveElement, "enabled");
                    scheme.autosaveInterval = ReadInt(autosaveElement, "interval", 10);
                    scheme.autosaveBackup = ReadBool(autosaveElement, "backup", true);
                }

                if (schemeElement.TryGetProperty("layers", out var layersElement) &&
                    layersElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var layer in layersElement.EnumerateArray())
                    {
                        scheme.layers.Add(new LayerRow
                        {
                            Key = ReadString(layer, "快捷键"),
                            Name = ReadString(layer, "图层名称"),
                            Color = ReadString(layer, "颜色"),
                            Desc = ReadString(layer, "说明"),
                            Dim = ReadChineseBool(layer, "尺寸标注"),
                            Fill = !string.IsNullOrWhiteSpace(ReadString(layer, "填充样式"))
                        });
                    }
                }

                _schemes.Add(scheme);
            }
        }

        private static string ReadString(JsonElement element, string property, string fallback = "")
        {
            if (!element.TryGetProperty(property, out var value))
                return fallback;
            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : value.ToString();
        }

        private static bool ReadBool(JsonElement element, string property, bool fallback = false)
        {
            if (!element.TryGetProperty(property, out var value))
                return fallback;
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => value.GetString()?.Equals("true", StringComparison.OrdinalIgnoreCase) == true,
                _ => fallback
            };
        }

        private static bool ReadChineseBool(JsonElement element, string property)
        {
            var value = ReadString(element, property);
            return value.Equals("是", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("1", StringComparison.OrdinalIgnoreCase);
        }

        private static int ReadInt(JsonElement element, string property, int fallback)
        {
            if (!element.TryGetProperty(property, out var value))
                return fallback;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                return number;
            return int.TryParse(value.ToString(), out number) ? number : fallback;
        }

        private static string PanelStatePath => System.IO.Path.Combine(C_toolsPaths.UserConfigFolder, "integrated_panel_state.json");

        private void LoadPersistedPanelState()
        {
            try
            {
                if (!File.Exists(PanelStatePath))
                    return;

                var state = JsonSerializer.Deserialize<PanelState>(File.ReadAllText(PanelStatePath), PanelStateJsonOptions);
                if (state?.Schemes == null || state.Schemes.Count == 0)
                    return;

                foreach (var scheme in state.Schemes)
                    NormalizeScheme(scheme);

                _schemes.Clear();
                _schemes.AddRange(state.Schemes);
                _scheme = _schemes.FirstOrDefault(s => string.Equals(s.name, state.SelectedScheme, StringComparison.OrdinalIgnoreCase)) ?? _schemes[0];
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板读取配置失败", ex);
            }
        }

        private bool TrySavePanelState()
        {
            try
            {
                C_toolsPaths.EnsureFolders();
                var state = new PanelState
                {
                    SelectedScheme = _scheme.name,
                    Schemes = _schemes
                };
                var json = JsonSerializer.Serialize(state, PanelStateJsonOptions);
                var tempPath = PanelStatePath + ".tmp";
                File.WriteAllText(tempPath, json);
                if (File.Exists(PanelStatePath))
                    File.Replace(tempPath, PanelStatePath, null);
                else
                    File.Move(tempPath, PanelStatePath);
                return true;
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板保存配置失败", ex);
                SetPanelStatus("方案配置保存失败。", false);
                return false;
            }
        }

        private void LoadPersistedCommandEdits()
        {
            try
            {
                var descriptions = CommandDescriptionStore.Load();
                foreach (var item in _catalog.SelectMany(static group => group.items))
                {
                    var command = CadPgpMerge.NormalizeTarget(item.c);
                    if (command.Length == 0)
                        continue;
                    if (descriptions.TryGetValue(command, out var description) && !string.IsNullOrWhiteSpace(description))
                    {
                        _descs[item.c] = description;
                        item.d = description;
                    }
                }

                var content = ReadCurrentPgpContent();
                if (string.IsNullOrWhiteSpace(content))
                    return;

                var aliasesByCommand = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in CadPgpMerge.ParseC_toolsBlockAliases(content))
                {
                    var command = CadPgpMerge.NormalizeTarget(entry.Target);
                    var alias = CadPgpMerge.NormalizeAlias(entry.Alias);
                    if (command.Length == 0 || alias.Length == 0)
                        continue;
                    if (!aliasesByCommand.TryGetValue(command, out var aliases))
                    {
                        aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        aliasesByCommand[command] = aliases;
                    }
                    aliases.Add(alias);
                }

                foreach (var item in _catalog.SelectMany(static group => group.items))
                {
                    var command = CadPgpMerge.NormalizeTarget(item.c);
                    if (command.Length == 0 || !aliasesByCommand.TryGetValue(command, out var aliases))
                        continue;
                    var value = string.Join(", ", aliases.OrderBy(static alias => alias, StringComparer.OrdinalIgnoreCase));
                    _aliases[item.c] = value;
                    item.a = value;
                }
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板读取命令编辑失败", ex);
            }
        }

        private static string ReadCurrentPgpContent()
        {
            try
            {
                var doc = AcAp.DocumentManager.MdiActiveDocument;
                if (doc != null && CadPgpMerge.TryReadAcadPgp(doc, out _, out var content))
                    return content;
                return File.Exists(C_toolsPaths.UserAcadPgpPath)
                    ? File.ReadAllText(C_toolsPaths.UserAcadPgpPath)
                    : "";
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板读取 acad.pgp 失败", ex);
                return "";
            }
        }

        private void OverlayPersistedLayerShortcuts()
        {
            if (_schemes.Count == 0)
                return;

            foreach (var scheme in _schemes)
                NormalizeScheme(scheme);

            try
            {
                var persisted = LayerShortcutStore.Load()
                    .Select(MapLayerEntryToRow)
                    .OrderBy(static row => row.Key, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(static row => row.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (persisted.Count > 0)
                    _schemes[0].layers = persisted;
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板读取图层快捷键失败", ex);
            }

            NormalizeScheme(_schemes[0]);
            NormalizeScheme(_scheme);
        }

        private void SeedDemoData()
        {
            _log.Add(new LogEntry{time="09:12",cmd="CCT",result="完成",cost="0.3s"});
            _log.Add(new LogEntry{time="09:15",cmd="F_DD",result="完成",cost="0.2s"});
            _log.Add(new LogEntry{time="09:18",cmd="V_QQQ",result="完成",cost="1.8s"});
            _log.Add(new LogEntry{time="09:20",cmd="F_DA",result="完成",cost="0.4s"});
            _log.Add(new LogEntry{time="09:22",cmd="F_DK",result="完成",cost="0.1s"});
            _statCommands=5; _statPlots=1; _statItems=120; _statAvg=0.6;
        }

        private void PopulateSchemeSelect()
        {
            SchemeSelect.Items.Clear();
            foreach (var s in _schemes)
                SchemeSelect.Items.Add(new ComboBoxItem { Content = s.displayName, Tag = s });
            SchemeSelect.SelectedIndex = _schemes.Count > 0 ? 0 : -1;
        }
        private static CmdItem I(string a, string c, string d) => new() { a=a, c=c, d=d };
        private static LayerRow L(string k, string n, string col, string desc) => new() { Key=k, Name=n, Color=col, Desc=desc, Dim=false, Fill=false };
        private static LayerRow CloneLayer(LayerRow layer) => new()
        {
            Key = (layer.Key ?? "").Trim(),
            Name = (layer.Name ?? "").Trim(),
            Color = (layer.Color ?? "").Trim(),
            Linetype = (layer.Linetype ?? "").Trim(),
            LineWeight = (layer.LineWeight ?? "").Trim(),
            Desc = (layer.Desc ?? "").Trim(),
            HatchStyleJson = (layer.HatchStyleJson ?? "").Trim(),
            Dim = layer.Dim && !layer.Fill,
            Fill = layer.Fill
        };

        private static LayerRow MapLayerEntryToRow(LayerShortcutEntry entry) => new()
        {
            Key = (entry.Alias ?? "").Trim(),
            Name = (entry.LayerName ?? "").Trim(),
            Color = entry.ColorIndex?.ToString() ?? "",
            Linetype = (entry.LinetypeName ?? "").Trim(),
            LineWeight = (entry.LineWeight ?? "").Trim(),
            Desc = (entry.Description ?? "").Trim(),
            HatchStyleJson = (entry.HatchStyle ?? "").Trim(),
            Dim = entry.RunDimensionWhenNoSelection && string.IsNullOrWhiteSpace(entry.HatchStyle),
            Fill = !string.IsNullOrWhiteSpace(entry.HatchStyle) || entry.RunHatchWhenNoSelection
        };

        private static void NormalizeLayerRow(LayerRow row)
        {
            row.Key = (row.Key ?? "").Trim();
            row.Name = (row.Name ?? "").Trim();
            row.Color = (row.Color ?? "").Trim();
            row.Linetype = (row.Linetype ?? "").Trim();
            row.LineWeight = (row.LineWeight ?? "").Trim();
            row.Desc = (row.Desc ?? "").Trim();
            row.HatchStyleJson = (row.HatchStyleJson ?? "").Trim();
            if (row.Fill)
                row.Dim = false;
        }

        private static void NormalizeScheme(Scheme scheme)
        {
            scheme.name ??= "";
            scheme.displayName = string.IsNullOrWhiteSpace(scheme.displayName) ? scheme.name : scheme.displayName;
            scheme.base_ ??= new Dictionary<string, string>();
            scheme.layers ??= new List<LayerRow>();
            for (var i = 0; i < scheme.layers.Count; i++)
                NormalizeLayerRow(scheme.layers[i]);
        }

        // ===== 事件绑定 =====
        private void WireEvents()
        {
            RailCommands.Checked += (_, _) => SwitchView("commands");
            RailUpdates.Checked += (_, _) => SwitchView("updates");
            RailConfig.Checked += (_, _) => SwitchView("config");
            RailData.Checked += (_, _) => SwitchView("data");

            ThemeToggle.Click += (_, _) =>
            {
                _dark = !_dark;
                ApplyTheme(_dark);
                RefreshDynamicTheme();
            };
            CloseBtn.Click += (_, _) => Close();

            CmdSearch.TextChanged += (_, _) => { _searchDebounce.Stop(); _searchDebounce.Start(); };
            AllCatsToggle.Checked += (_, _) => { if (_syncingAllCatsToggle) return; SetAllCats(true); };
            AllCatsToggle.Unchecked += (_, _) => { if (_syncingAllCatsToggle) return; SetAllCats(false); };
            UpdateAllCatsToggleText();

            ChannelStable.Checked += (_, _) => SetPanelStatus("已选择稳定版更新源。", true);
            ChannelPreview.Checked += (_, _) => SetPanelStatus(
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PreviewManifestEnvironmentVariable))
                    ? "未配置预览版更新源，将使用稳定版清单。"
                    : "已选择预览版更新源。", true);
            CheckUpdateBtn.Click += async (_, _) => await CheckForUpdatesAsync();
            ReleaseNotesToggle.Checked += (_, _) => ReleaseNotesBody.Visibility = Visibility.Visible;
            ReleaseNotesToggle.Unchecked += (_, _) => ReleaseNotesBody.Visibility = Visibility.Collapsed;

            SchemeSelect.SelectionChanged += (_, _) =>
            {
                if (SchemeSelect.SelectedItem is ComboBoxItem cbi && cbi.Tag is Scheme s)
                {
                    _scheme = s;
                    ApplyScheme();
                    TrySavePanelState();
                }
            };
            NewSchemeBtn.Click += (_, _) => NewScheme();
            RenameSchemeBtn.Click += (_, _) => OpenSchemeModal("重命名方案", null, _scheme.displayName, "确认", false, v =>
            {
                var name = v?.Trim();
                if (name == null || name.Length == 0) return;
                _scheme.displayName = name;
                if (_scheme.name.StartsWith("初始化文件", StringComparison.Ordinal)) _scheme.name = _scheme.displayName;
                RefreshSchemeCombo();
                TrySavePanelState();
                ShowToast("已重命名为「" + _scheme.displayName + "」");
            });
            DelSchemeBtn.Click += (_, _) =>
            {
                if (_schemes.Count <= 1) return;
                OpenSchemeModal("删除方案", "确定要删除「" + _scheme.displayName + "」吗？此操作不可撤销。", null, "删除", true, _ =>
                {
                    _schemes.Remove(_scheme); _scheme = _schemes[0]; RefreshSchemeCombo(); ApplyScheme(); TrySavePanelState(); ShowToast("已删除方案");
                });
            };

            TabBase.Checked += (_, _) => ShowTab("base");
            TabPlot.Checked += (_, _) => ShowTab("plot");
            TabAutosave.Checked += (_, _) => ShowTab("autosave");
            TabLayer.Checked += (_, _) => ShowTab("layer");

            LayerAdd.Click += (_, _) => AddLayer();
            LayerImport.Click += (_, _) => ImportLayers();

            ModalCancel.Click += (_, _) => ModalOverlay.Visibility = Visibility.Collapsed;
            ModalConfirm.Click += (_, _) => { _modalConfirm?.Invoke(ModalInput.Visibility == Visibility.Visible ? ModalInput.Text : null); ModalOverlay.Visibility = Visibility.Collapsed; };
            ModalInput.KeyDown += (_, e) => { if (e.Key == Key.Enter) ModalConfirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            KeyDown += (_, e) => { if (e.Key == Key.Escape && ModalOverlay.Visibility == Visibility.Visible) ModalOverlay.Visibility = Visibility.Collapsed; };
        }

        // ===== 主题 =====
        private void ApplyTheme(bool dark)
        {
            var p = dark ? DarkPalette : LightPalette;
            foreach (var kv in p)
                Resources[kv.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(kv.Value));
            ThemeIcon.Data = Geometry.Parse(dark ? MoonData : SunData);
            LogoDark.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
            LogoLight.Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetLogoSources()
        {
            var darkLogo = TryLoadLogo("logo.ico");
            if (darkLogo != null)
                LogoDark.Source = darkLogo;
            var lightLogo = TryLoadLogo("logo-amber.png");
            if (lightLogo != null)
                LogoLight.Source = lightLogo;
        }

        private static ImageSource? TryLoadLogo(string fileName)
        {
            var assemblyDir = System.IO.Path.GetDirectoryName(typeof(IntegratedPanelWindow).Assembly.Location) ?? AppContext.BaseDirectory;
            var candidates = new[]
            {
                System.IO.Path.Combine(assemblyDir, fileName),
                System.IO.Path.Combine(AppContext.BaseDirectory, fileName),
                System.IO.Path.Combine(Environment.CurrentDirectory, fileName)
            };

            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate))
                    continue;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(candidate, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }

            return null;
        }

        private void RefreshDynamicTheme()
        {
            RenderCommands();
            ApplyScheme();
            RenderData();
        }

        // ===== 视图切换 =====
        private void SwitchView(string view)
        {
            ViewCommands.Visibility = view == "commands" ? Visibility.Visible : Visibility.Collapsed;
            ViewUpdates.Visibility = view == "updates" ? Visibility.Visible : Visibility.Collapsed;
            ViewConfig.Visibility = view == "config" ? Visibility.Visible : Visibility.Collapsed;
            ViewData.Visibility = view == "data" ? Visibility.Visible : Visibility.Collapsed;
            if (view == "config")
                TabLayer.IsChecked = true;
            if (view == "data") RenderData();
        }

        // ===== 命令视图 =====
        private List<CmdGroup> FilterCatalog(string q)
        {
            if (string.IsNullOrEmpty(q)) return _catalog;
            var ql = q.ToLower();
            var res = new List<CmdGroup>();
            foreach (var g in _catalog)
            {
                var items = g.items.Where(it => (it.a??"").ToLower().Contains(ql) || (it.c??"").ToLower().Contains(ql) || (it.d??"").ToLower().Contains(ql)).ToList();
                if (items.Count > 0) res.Add(new CmdGroup { cat = g.cat, items = items });
            }
            return res;
        }
        private int TotalItems(List<CmdGroup> list) { int n = 0; foreach (var g in list) n += g.items.Count; return n; }

        private void RenderCommands()
        {
            CmdListHost.Children.Clear();
            _catToggles.Clear();
            var list = FilterCatalog(_query);
            int total = TotalItems(_catalog);
            CmdCount.Text = "共 " + TotalItems(list) + " 条 / " + total + " 条";

            if (list.Count == 0)
            {
                CmdListHost.Children.Add(EmptyState("没有匹配的命令"));
                return;
            }

            foreach (var g in list)
            {
                var catBorder = new Border { Background = (Brush)Resources["BgSurface"], BorderBrush = (Brush)Resources["Border"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 8) };
                var catStack = new StackPanel();

                var chev = new Path { Data = Geometry.Parse(ChevronData), Stretch = Stretch.Uniform, Stroke = (Brush)Resources["Text3"], StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Fill = Brushes.Transparent, Width = 14, Height = 14, Margin = new Thickness(0, 0, 8, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
                chev.RenderTransform = new RotateTransform(90);
                var body = new StackPanel();
                var head = new Grid { Cursor = Cursors.Hand };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.Margin = new Thickness(12, 8, 12, 8);
                Grid.SetColumn(chev, 0); head.Children.Add(chev);
                var name = new TextBlock { Text = g.cat, Foreground = (Brush)Resources["Text1"], FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 1); head.Children.Add(name);
                var count = new TextBlock { Text = g.items.Count.ToString(), Foreground = (Brush)Resources["Text3"], FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(count, 2); head.Children.Add(count);
                head.MouseLeftButtonDown += (_, _) => ToggleCat(chev, body);
                catStack.Children.Add(head);

                var sep = new Border { BorderBrush = (Brush)Resources["Border"], BorderThickness = new Thickness(0, 1, 0, 0) };
                catStack.Children.Add(sep);

                foreach (var it in g.items) body.Children.Add(BuildCmdRow(it));
                catStack.Children.Add(body);

                catBorder.Child = catStack;
                CmdListHost.Children.Add(catBorder);
                _catToggles.Add((chev, body));
            }

            ApplyAllCatsState();
        }

        private FrameworkElement BuildCmdRow(CmdItem it)
        {
            var row = new Grid { Margin = new Thickness(12, 6, 12, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var alias = it.a;
            if (_aliases.TryGetValue(it.c, out var av)) alias = av;
            var desc = it.d;
            if (_descs.TryGetValue(it.c, out var dv)) desc = dv;

            var aliasBox = new TextBox
            {
                Text = alias,
                Width = double.NaN,
                MinWidth = 0,
                Height = 24,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Resources["AccentText"],
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                BorderBrush = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                TextAlignment = TextAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 12, 0),
                CaretBrush = (Brush)Resources["Accent"]
            };
            aliasBox.SetResourceReference(TextBox.ForegroundProperty, "AccentText");
            aliasBox.GotKeyboardFocus += (_, e) => { aliasBox.Background = Brushes.Transparent; aliasBox.BorderThickness = new Thickness(0); aliasBox.BorderBrush = Brushes.Transparent; };
            aliasBox.LostKeyboardFocus += (_, e) => { aliasBox.Background = Brushes.Transparent; aliasBox.BorderThickness = new Thickness(0); aliasBox.BorderBrush = Brushes.Transparent; CommitAlias(it.c, aliasBox, true); };
            aliasBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Keyboard.ClearFocus(); } };
            Grid.SetColumn(aliasBox, 0); row.Children.Add(aliasBox);

            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var cmdName = new TextBlock { Text = it.c, Foreground = (Brush)Resources["Text3"], FontSize = 11, Margin = new Thickness(4, 0, 0, 0) };
            var descBox = new TextBox { Text = desc, Height = 24, FontSize = 13, Foreground = (Brush)Resources["Text1"], Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 0, 4, 0) };
            descBox.SetResourceReference(TextBox.ForegroundProperty, "Text1");
            descBox.GotKeyboardFocus += (_, e) => { descBox.Background = (Brush)Resources["BgSurface"]; descBox.BorderBrush = (Brush)Resources["Accent"]; };
            descBox.LostKeyboardFocus += (_, e) => { descBox.Background = Brushes.Transparent; descBox.BorderBrush = Brushes.Transparent; CommitAlias(it.c, descBox, false); };
            descBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Keyboard.ClearFocus(); } };
            meta.Children.Add(descBox);
            meta.Children.Add(cmdName);
            Grid.SetColumn(meta, 1); row.Children.Add(meta);

            return row;
        }

        private void CommitAlias(string cmd, TextBox box, bool isAlias)
        {
            var v = box.Text.Trim();
            if (string.IsNullOrEmpty(v)) { box.Text = OriginalValue(cmd, isAlias); return; }
            if (isAlias) { _aliases[cmd] = v; SyncCatalog(cmd, "a", v); }
            else { _descs[cmd] = v; SyncCatalog(cmd, "d", v); }
            PersistCommandCatalog();
        }

        private List<CommandCatalogRow> SnapshotCommandRows()
        {
            var rows = new List<CommandCatalogRow>();
            foreach (var group in _catalog)
            {
                foreach (var item in group.items)
                {
                    var cmd = CadPgpMerge.NormalizeTarget(item.c);
                    if (cmd.Length == 0)
                        continue;

                    var row = new CommandCatalogRow(cmd, item.a ?? "", "集成面板", GetCmdCategory(cmd))
                    {
                        Alias = item.a ?? "",
                        Description = item.d ?? "",
                        IsUserModified = true
                    };
                    rows.Add(row);
                }
            }

            return rows;
        }

        private static List<PgpAliasDto> CollectCommandAliases(IEnumerable<CommandCatalogRow> rows)
        {
            var list = new List<PgpAliasDto>();
            foreach (var row in rows)
            {
                var target = CadPgpMerge.NormalizeTarget(row.CommandName);
                if (target.Length == 0 || CadPgpMerge.IsLegacyLayerShortcutPgpMacro(target))
                    continue;

                foreach (var alias in row.EnumerateAliasTokensForCommandSave())
                    list.Add(new PgpAliasDto { Alias = alias, Target = target });
            }

            return list;
        }

        private static bool TryFindDuplicateAlias(IEnumerable<PgpAliasDto> aliases, out string alias, out string firstTarget, out string secondTarget)
        {
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            alias = "";
            firstTarget = "";
            secondTarget = "";
            foreach (var dto in aliases)
            {
                var normalizedAlias = CadPgpMerge.NormalizeAlias(dto.Alias);
                var normalizedTarget = CadPgpMerge.NormalizeTarget(dto.Target);
                if (normalizedAlias.Length == 0 || normalizedTarget.Length == 0)
                    continue;
                if (seen.TryGetValue(normalizedAlias, out var existing))
                {
                    if (string.Equals(existing, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                        continue;
                    alias = normalizedAlias;
                    firstTarget = existing;
                    secondTarget = normalizedTarget;
                    return true;
                }

                seen[normalizedAlias] = normalizedTarget;
            }

            return false;
        }

        private void PersistCommandCatalog()
        {
            var rows = SnapshotCommandRows();
            var aliases = CollectCommandAliases(rows);
            if (TryFindDuplicateAlias(aliases, out var duplicateAlias, out var firstTarget, out var secondTarget))
            {
                SetPanelStatus($"别名 {duplicateAlias} 重复，未写入 PGP", false);
                ShowToast("别名重复，未保存");
                return;
            }

            try
            {
                CommandDescriptionStore.CollectFromRows(rows);
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板保存命令说明失败", ex);
                SetPanelStatus("命令说明保存失败", false);
                ShowToast("说明保存失败：" + ex.Message);
                return;
            }

            var skipped = new List<string>();
            var block = CadPgpMerge.BuildAliasBlock(aliases, skipped);
            var result = CadPgpMerge.ApplyToDiscoveredPgp(AcAp.DocumentManager.MdiActiveDocument, block);
            if (!result.Ok)
            {
                SetPanelStatus("PGP 写入失败", false);
                ShowToast("PGP 写入失败");
                return;
            }

            var doc = AcAp.DocumentManager.MdiActiveDocument;
            var reloadNote = "";
            if (doc != null)
            {
                var reload = CadPgpReload.TryReloadPgp(doc);
                reloadNote = reload.Ok ? "，已请求重载 PGP" : "，PGP 已写入但需 REINIT/重启";
            }

            var skippedNote = skipped.Count > 0 ? $"，跳过 {skipped.Count} 条非法别名" : "";
            SetPanelStatus("命令别名/说明已保存" + reloadNote + skippedNote, true);
            ShowToast("已保存到 PGP/说明文件");
        }

        private void SetPanelStatus(string message, bool success)
        {
            StatusMsg.Text = message;
            StatusDot.Fill = (Brush)Resources[success ? "Success" : "Error"];
        }
        private string OriginalValue(string cmd, bool isAlias)
        {
            foreach (var g in _catalog) foreach (var it in g.items) if (it.c == cmd) return isAlias ? it.a : it.d;
            return cmd;
        }
        private void SyncCatalog(string cmd, string field, string value)
        {
            foreach (var g in _catalog) foreach (var it in g.items) if (it.c == cmd) { if (field == "a") it.a = value; else it.d = value; }
        }
        private void ToggleCat(Path chev, StackPanel body)
        {
            bool open = body.Visibility == Visibility.Visible;
            body.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            ((RotateTransform)chev.RenderTransform).Angle = open ? 0 : 90;
            SyncAllCatsToggleState();
        }
        private void SetAllCats(bool open)
        {
            _allCatsExpanded = open;
            foreach (var (chev, body) in _catToggles)
            {
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                ((RotateTransform)chev.RenderTransform).Angle = open ? 90 : 0;
            }
            UpdateAllCatsToggleText();
        }
        private void ApplyAllCatsState()
        {
            foreach (var (chev, body) in _catToggles)
            {
                body.Visibility = _allCatsExpanded ? Visibility.Visible : Visibility.Collapsed;
                ((RotateTransform)chev.RenderTransform).Angle = _allCatsExpanded ? 90 : 0;
            }
            UpdateAllCatsToggleText();
        }
        private void SyncAllCatsToggleState()
        {
            _allCatsExpanded = _catToggles.Count > 0 && _catToggles.All(x => x.body.Visibility == Visibility.Visible);
            UpdateAllCatsToggleText();
        }
        private void UpdateAllCatsToggleText()
        {
            if (AllCatsToggle == null) return;
            _syncingAllCatsToggle = true;
            try
            {
                AllCatsToggle.IsChecked = _allCatsExpanded;
                AllCatsToggle.Content = _allCatsExpanded ? "全部折叠" : "全部展开";
            }
            finally
            {
                _syncingAllCatsToggle = false;
            }
        }
        private FrameworkElement EmptyState(string msg)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 40) };
            var vb = new Viewbox { Width = 32, Height = 32, Margin = new Thickness(0, 0, 0, 8), Opacity = 0.6 };
            vb.Child = new Path { Data = Geometry.Parse(EmptyData), Stretch = Stretch.Uniform, Stroke = (Brush)Resources["Text3"], StrokeThickness = 1.6, Fill = Brushes.Transparent };
            sp.Children.Add(vb);
            sp.Children.Add(new TextBlock { Text = msg, Foreground = (Brush)Resources["Text3"], FontSize = 12 });
            return sp;
        }

        // ===== 更新视图 =====
        private void ApplyLatest()
        {
            var current = GetCurrentProductVersion();
            VerChip.Text = current;
            CurVersion.Text = current;
            var localManifest = FindLocalManifestPath();
            if (localManifest == null)
                return;

            try
            {
                var manifest = JsonSerializer.Deserialize<UpdateManifestInfo>(File.ReadAllText(localManifest), new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    PropertyNameCaseInsensitive = true
                });
                if (manifest != null)
                    ApplyManifest(manifest, new Uri(localManifest));
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板读取本地更新清单失败", ex);
            }
        }

        private async Task CheckForUpdatesAsync()
        {
            _updateCancellation?.Cancel();
            _updateCancellation?.Dispose();
            _updateCancellation = new CancellationTokenSource();
            var cancellationToken = _updateCancellation.Token;
            CheckUpdateBtn.IsEnabled = false;
            UpdateStateText.Text = "检查中...";
            UpdateStateBadge.Background = (Brush)Resources["Accent"];
            UpdProgress.Visibility = Visibility.Visible;
            UpdMeta.Visibility = Visibility.Visible;
            UpdProgress.Value = 0;
            SetPanelStatus("正在检查更新清单...", false);
            UpdProgress.Value = 8;
            UpdPct.Text = "8%";
            UpdStage.Text = "连接更新源...";

            try
            {
                var manifestUrl = ResolveUpdateManifestUrl();
                var json = await ReadManifestAsync(manifestUrl, cancellationToken);
                UpdProgress.Value = 58;
                UpdPct.Text = "58%";
                UpdStage.Text = "解析版本信息...";
                var manifest = JsonSerializer.Deserialize<UpdateManifestInfo>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    PropertyNameCaseInsensitive = true
                });
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version))
                    throw new InvalidDataException("更新清单缺少版本号。");

                ApplyManifest(manifest, ResolveManifestUri(manifestUrl));
                var isNewer = CompareVersions(manifest.Version, GetCurrentProductVersion()) > 0;
                UpdProgress.Value = 100;
                UpdPct.Text = "100%";
                UpdStage.Text = isNewer ? "发现新版本" : "已是最新";
                UpdateStateText.Text = isNewer ? "有可用更新" : "已是最新";
                UpdateStateBadge.Background = (Brush)Resources[isNewer ? "Warning" : "BadgeOkBg"];
                SetPanelStatus(isNewer ? $"发现 C_TOOL {FormatVersion(manifest.Version)}，请使用安装器更新。" : "更新检查完成，当前已是最新。", true);
            }
            catch (OperationCanceledException)
            {
                UpdStage.Text = "已取消";
                SetPanelStatus("更新检查已取消。", false);
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板检查更新失败", ex);
                UpdateStateText.Text = "检查失败";
                UpdateStateBadge.Background = (Brush)Resources["Error"];
                UpdStage.Text = "检查失败";
                SetPanelStatus("更新检查失败：" + ex.Message, false);
            }
            finally
            {
                CheckUpdateBtn.IsEnabled = true;
            }
        }

        private static async Task<string> ReadManifestAsync(string location, CancellationToken cancellationToken)
        {
            if (Uri.TryCreate(location, UriKind.Absolute, out var uri) && uri.IsFile)
                return await Task.Run(() => File.ReadAllText(uri.LocalPath), cancellationToken);
            if (File.Exists(location))
                return await Task.Run(() => File.ReadAllText(System.IO.Path.GetFullPath(location)), cancellationToken);
            using var response = await UpdateHttpClient.GetAsync(location, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        private void ApplyManifest(UpdateManifestInfo manifest, Uri source)
        {
            var version = FormatVersion(manifest.Version);
            TargetCad.Text = string.IsNullOrWhiteSpace(manifest.Cad) ? "2024" : manifest.Cad;
            BundleName.Text = string.IsNullOrWhiteSpace(manifest.BundleName) ? "C_TOOL_2024.bundle" : manifest.BundleName;
            PublishedAt.Text = FormatPublishedAt(manifest.PublishedAtUtc);
            UpdateSource.Text = string.IsNullOrWhiteSpace(manifest.BundleZipUrl) ? source.ToString() : manifest.BundleZipUrl;
            ReleaseNotesTitle.Text = version + (PublishedAt.Text == "—" ? "" : " · " + PublishedAt.Text);
            ReleaseNotesList.ItemsSource = (manifest.ReleaseNotes ?? "")
                .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(static line => line.Trim())
                .Where(static line => line.Length > 0)
                .ToList();
        }

        private string ResolveUpdateManifestUrl()
        {
            var usePreview = Environment.GetEnvironmentVariable(PreviewManifestEnvironmentVariable);
            if (ChannelPreview.IsChecked == true && !string.IsNullOrWhiteSpace(usePreview))
                return usePreview.Trim();

            var configured = Environment.GetEnvironmentVariable(UpdateManifestEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(configured))
                return configured.Trim();

            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\C_TOOL", writable: false);
                var registryUrl = key?.GetValue("UpdateManifestUrl") as string;
                var normalizedUrl = registryUrl?.Trim();
                if (normalizedUrl != null && normalizedUrl.Length > 0)
                    return normalizedUrl;
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("读取更新清单注册表配置失败", ex);
            }

            return FindLocalManifestPath() ?? DefaultUpdateManifestUrl;
        }

        private static string? FindLocalManifestPath()
        {
            var candidates = new[]
            {
                System.IO.Path.Combine(AppContext.BaseDirectory, "latest.json"),
                System.IO.Path.Combine(Environment.CurrentDirectory, "latest.json")
            };
            return candidates.FirstOrDefault(File.Exists);
        }

        private static Uri ResolveManifestUri(string location)
        {
            if (Uri.TryCreate(location, UriKind.Absolute, out var uri))
                return uri;
            return new Uri(System.IO.Path.GetFullPath(location));
        }

        private static int CompareVersions(string left, string right)
        {
            static Version Parse(string value)
            {
                var normalized = (value ?? "").Trim().TrimStart('v', 'V');
                var dash = normalized.IndexOf('-');
                if (dash >= 0) normalized = normalized[..dash];
                return Version.TryParse(normalized, out var version) ? version : new Version(0, 0, 0);
            }

            return Parse(left).CompareTo(Parse(right));
        }

        private static string FormatVersion(string value) =>
            string.IsNullOrWhiteSpace(value) ? "V—" : "V" + value.Trim().TrimStart('v', 'V');

        private static string GetCurrentProductVersion()
        {
            var version = typeof(IntegratedPanelWindow).Assembly.GetName().Version;
            return FormatVersion(version?.ToString(3) ?? "0.0.0");
        }

        private static string FormatPublishedAt(string value)
        {
            return DateTimeOffset.TryParse(value, out var date)
                ? date.ToLocalTime().ToString("yyyy/M/d")
                : "—";
        }

        // ===== 配置视图 =====
        private void ShowTab(string tab)
        {
            PaneBase.Visibility = tab == "base" ? Visibility.Visible : Visibility.Collapsed;
            PanePlot.Visibility = tab == "plot" ? Visibility.Visible : Visibility.Collapsed;
            PaneAutosave.Visibility = tab == "autosave" ? Visibility.Visible : Visibility.Collapsed;
            PaneLayer.Visibility = tab == "layer" ? Visibility.Visible : Visibility.Collapsed;
        }
        private static readonly string[] BaseOrder = { "dimStyleName", "dimStyleGroupPrefix", "mLeaderStyleName", "textStyleName" };
        private static string HumanKey(string key) => key switch
        {
            "dimStyleName" => "标注样式",
            "dimStyleGroupPrefix" => "标注样式组前缀",
            "mLeaderStyleName" => "多重引线样式",
            "textStyleName" => "文字样式",
            "plotStyle" => "打印样式",
            _ => key
        };

        private void ApplyScheme()
        {
            NormalizeScheme(_scheme);
            ConfigSchemeName.Text = _scheme.displayName;
            _baseFieldInputs.Clear();
            BaseFieldsHost.Children.Clear();
            var keys = new List<string>(BaseOrder);
            foreach (var k in _scheme.base_.Keys) if (!keys.Contains(k)) keys.Add(k);
            foreach (var key in keys)
            {
                if (!_scheme.base_.ContainsKey(key)) continue;
                var wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                var lbl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                lbl.Children.Add(new TextBlock { Text = HumanKey(key), Foreground = (Brush)Resources["Text2"], FontSize = 12 });
                lbl.Children.Add(new TextBlock { Text = key, Foreground = (Brush)Resources["Text3"], FontSize = 11, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(4, 0, 0, 0) });
                wrap.Children.Add(lbl);
                var input = new TextBox { Style = (Style)Resources["TextBoxStyle"], Text = _scheme.base_[key] ?? "" };
                wrap.Children.Add(input);
                _baseFieldInputs[key] = input;
                BaseFieldsHost.Children.Add(wrap);
            }

            // plot
            PlotPlotStyle.Text = _scheme.plotStyle ?? "C_tool.ctb";

            // autosave
            AutosaveEnabled.IsChecked = _scheme.autosaveEnabled;
            AutosaveInterval.Text = _scheme.autosaveInterval.ToString();
            AutosaveBackup.IsChecked = _scheme.autosaveBackup;

            DelSchemeBtn.IsEnabled = _schemes.Count > 1;
            RenderLayerTable();
        }

        private void RenderLayerTable()
        {
            NormalizeScheme(_scheme);
            LayerTableHost.Children.Clear();
            var layers = _scheme.layers;
            if (layers == null || layers.Count == 0) { LayerTableHost.Visibility = Visibility.Collapsed; LayerEmpty.Visibility = Visibility.Visible; return; }
            LayerTableHost.Visibility = Visibility.Visible;
            LayerEmpty.Visibility = Visibility.Collapsed;

            // 表头
            var header = MakeLayerRow(new LayerRow { Key = "快捷键", Name = "图层名称", Color = "颜色", Desc = "说明" }, null, true);
            header.BorderBrush = (Brush)Resources["Border"]; header.BorderThickness = new Thickness(0, 0, 0, 1);
            LayerTableHost.Children.Add(header);

            foreach (var layer in layers)
            {
                var row = MakeLayerRow(layer, layer, false);
                row.BorderBrush = (Brush)Resources["Border"]; row.BorderThickness = new Thickness(0, 0, 0, 1);
                row.MouseEnter += (_, _) => row.Background = (Brush)Resources["BgHover"];
                row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
                LayerTableHost.Children.Add(row);
            }
        }
        private Border MakeLayerRow(LayerRow data, LayerRow bound, bool isHeader)
        {
            var row = new Border { Padding = new Thickness(8, 6, 8, 6) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

            Action<string, int, bool> addHeader = (text, col, mono) =>
            {
                var tb = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = isHeader ? 11 : 12 };
                tb.Foreground = isHeader ? (Brush)Resources["Text3"] : (mono ? (Brush)Resources["Text2"] : (Brush)Resources["Text1"]);
                if (mono) tb.FontFamily = new FontFamily("Consolas");
                if (isHeader) tb.FontWeight = FontWeights.Medium;
                Grid.SetColumn(tb, col); g.Children.Add(tb);
            };
            if (isHeader || bound == null)
            {
                addHeader(data.Key, 0, true);
                addHeader(data.Name, 1, false);
                addHeader(data.Color, 2, true);
                addHeader(data.Desc, 3, false);
            }
            else
            {
                AddLayerEditor(g, 0, bound.Key, true, value => bound.Key = value, "图层快捷键，例如 A1、L1");
                AddLayerEditor(g, 1, bound.Name, false, value => bound.Name = value, "图层名称");
                AddLayerEditor(g, 2, bound.Color, true, value => bound.Color = value, "ACI 颜色编号，例如 1、7");
                AddLayerEditor(g, 3, bound.Desc, false, value => bound.Desc = value, "图层说明");
            }

            if (!isHeader && bound != null)
            {
                var dimBtn = MakeToggleBox(true, bound.Dim);
                var fillBtn = MakeToggleBox(false, bound.Fill);
                dimBtn.Click += (_, _) =>
                {
                    try
                    {
                        var isOn = dimBtn.IsChecked == true;
                        bound.Dim = isOn;
                        if (isOn)
                        {
                            bound.Fill = false;
                            fillBtn.IsChecked = false;
                        }

                        ShowToast("尺寸标注：" + (bound.Dim ? "已开启" : "已关闭"));
                    }
                    catch (Exception ex)
                    {
                        C_toolsDiagnostics.LogNonFatal("集成面板切换尺寸标注失败", ex);
                        SetPanelStatus("切换尺寸标注失败。", false);
                        ShowToast("尺寸标注切换失败");
                    }
                };
                Grid.SetColumn(dimBtn, 4); g.Children.Add(dimBtn);
                fillBtn.Click += (_, _) =>
                {
                    try
                    {
                        fillBtn.IsChecked = bound.Fill;
                        PickHatchStyle(bound);
                    }
                    catch (Exception ex)
                    {
                        C_toolsDiagnostics.LogNonFatal("集成面板切换填充样式失败", ex);
                        SetPanelStatus("切换填充样式失败。", false);
                        ShowToast("填充样式切换失败");
                    }
                };
                Grid.SetColumn(fillBtn, 5); g.Children.Add(fillBtn);
            }
            else
            {
                var h1 = new TextBlock { Text = "尺寸标注", Foreground = (Brush)Resources["Text3"], FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(h1, 4); g.Children.Add(h1);
                var h2 = new TextBlock { Text = "填充样式", Foreground = (Brush)Resources["Text3"], FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(h2, 5); g.Children.Add(h2);
            }
            row.Child = g;
            return row;
        }

        private void PickHatchStyle(LayerRow row)
        {
            var doc = AcAp.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                SetPanelStatus("无活动图纸，无法在图纸中选择填充。", false);
                ShowToast("无活动图纸");
                return;
            }

            HatchStylePickSession.Begin(
                Dispatcher,
                snap =>
                {
                    row.HatchStyleJson = snap.ToJson();
                    row.Fill = true;
                    row.Dim = false;
                    RenderLayerTable();
                    SetPanelStatus("已记录填充样式。", true);
                    ShowToast("填充样式已更新");
                },
                ShowAfterHatchStylePick);

            Hide();
            doc.SendStringToExecute("._" + PluginCommandIds.PickHatchStyle + "\n", true, false, false);
        }

        private void ShowAfterHatchStylePick()
        {
            RenderLayerTable();
            Show();
            Activate();
        }

        private void AddLayerEditor(Grid grid, int column, string value, bool mono, Action<string> apply, string toolTip)
        {
            var editorState = new LayerEditorState
            {
                OriginalText = value ?? "",
                Apply = apply
            };
            var box = new TextBox
            {
                Text = value ?? "",
                Height = 24,
                Padding = new Thickness(4, 0, 4, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                FontSize = 12,
                ToolTip = toolTip,
                IsReadOnly = true,
                Cursor = Cursors.Arrow,
                Tag = editorState
            };
            box.Foreground = mono ? (Brush)Resources["Text2"] : (Brush)Resources["Text1"];
            if (mono)
                box.FontFamily = new FontFamily("Consolas");
            box.MouseDoubleClick += (_, e) =>
            {
                if (box.IsReadOnly)
                {
                    BeginLayerEdit(box);
                    e.Handled = true;
                }
            };
            box.GotKeyboardFocus += (_, _) =>
            {
                if (!box.IsReadOnly)
                {
                    box.Background = (Brush)Resources["BgSurface"];
                    box.BorderBrush = (Brush)Resources["Accent"];
                }
            };
            box.LostKeyboardFocus += (_, _) =>
            {
                CommitLayerEditor(box);
            };
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                    Keyboard.ClearFocus();
                else if (e.Key == Key.Escape)
                {
                    if (box.Tag is LayerEditorState state)
                        box.Text = state.OriginalText;
                    Keyboard.ClearFocus();
                }
            };
            Grid.SetColumn(box, column);
            grid.Children.Add(box);
        }

        private void BeginLayerEdit(TextBox box)
        {
            if (box.Tag is LayerEditorState state)
                state.OriginalText = box.Text ?? "";
            box.IsReadOnly = false;
            box.Cursor = Cursors.IBeam;
            box.Background = (Brush)Resources["BgSurface"];
            box.BorderBrush = (Brush)Resources["Accent"];
            box.Focus();
            box.SelectAll();
        }

        private void CommitActiveLayerEditors()
        {
            foreach (var box in EnumerateVisualDescendants<TextBox>(LayerTableHost))
            {
                if (!box.IsReadOnly)
                    CommitLayerEditor(box);
            }
        }

        private static void CommitLayerEditor(TextBox box)
        {
            if (box.Tag is LayerEditorState state)
            {
                state.Apply?.Invoke(box.Text ?? "");
                state.OriginalText = box.Text ?? "";
            }

            box.IsReadOnly = true;
            box.Cursor = Cursors.Arrow;
            box.Background = Brushes.Transparent;
            box.BorderBrush = Brushes.Transparent;
        }

        private static IEnumerable<T> EnumerateVisualDescendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null)
                yield break;

            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T matched)
                    yield return matched;

                foreach (var descendant in EnumerateVisualDescendants<T>(child))
                    yield return descendant;
            }
        }

        private ToggleButton MakeToggleBox(bool isDim, bool on)
        {
            var btn = new ToggleButton
            {
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                IsChecked = on,
                BorderBrush = (Brush)Resources["Text3"],
                Foreground = (Brush)Resources["Accent"],
                Background = Brushes.Transparent
            };
            btn.Template = BuildToggleBoxTemplate(isDim);
            return btn;
        }

        private ControlTemplate BuildToggleBoxTemplate(bool isDim)
        {
            var ct = new ControlTemplate(typeof(ToggleButton));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.WidthProperty, 14.0);
            border.SetValue(Border.HeightProperty, 14.0);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(isDim ? 7 : 2));
            border.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            border.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            if (isDim)
            {
                var dot = new FrameworkElementFactory(typeof(Ellipse));
                dot.SetValue(Ellipse.WidthProperty, 6.0);
                dot.SetValue(Ellipse.HeightProperty, 6.0);
                dot.SetValue(Ellipse.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                dot.SetValue(Ellipse.VerticalAlignmentProperty, VerticalAlignment.Center);
                dot.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
                });
                dot.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsChecked")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
                    Converter = BoolToVisibilityConverter
                });
                border.AppendChild(dot);
            }
            else
            {
                var stripeHost = new FrameworkElementFactory(typeof(Viewbox));
                stripeHost.SetValue(Viewbox.WidthProperty, 10.0);
                stripeHost.SetValue(Viewbox.HeightProperty, 10.0);
                stripeHost.SetValue(Viewbox.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                stripeHost.SetValue(Viewbox.VerticalAlignmentProperty, VerticalAlignment.Center);
                stripeHost.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsChecked")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
                    Converter = BoolToVisibilityConverter
                });

                var stripePath = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
                stripePath.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M1,9 L9,1 M-1,5 L5,-1 M5,11 L11,5"));
                stripePath.SetValue(System.Windows.Shapes.Path.StretchProperty, Stretch.None);
                stripePath.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 1.2);
                stripePath.SetBinding(System.Windows.Shapes.Path.StrokeProperty, new System.Windows.Data.Binding("Foreground")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
                });

                stripeHost.AppendChild(stripePath);
                border.AppendChild(stripeHost);
            }

            ct.VisualTree = border;

            var trigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            trigger.Setters.Add(new Setter(Control.BorderBrushProperty, (Brush)Resources["Accent"]));

            ct.Triggers.Add(trigger);
            return ct;
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (_saveClosingInProgress)
                return;

            if (!ApplyConfig(showToast: false))
            {
                e.Cancel = true;
                return;
            }

            _saveClosingInProgress = true;
            _updateCancellation?.Cancel();
        }

        private bool ApplyConfig(bool showToast = true)
        {
            Keyboard.ClearFocus();
            CommitActiveLayerEditors();
            _scheme.base_.Clear();
            foreach (var kv in _baseFieldInputs) _scheme.base_[kv.Key] = kv.Value.Text;
            _scheme.plotStyle = PlotPlotStyle.Text;
            int interval = 10;
            if (int.TryParse(AutosaveInterval.Text, out var iv)) interval = Math.Min(120, Math.Max(1, iv));
            AutosaveInterval.Text = interval.ToString();
            _scheme.autosaveEnabled = AutosaveEnabled.IsChecked == true;
            _scheme.autosaveInterval = interval;
            _scheme.autosaveBackup = AutosaveBackup.IsChecked == true;
            if (!SaveLayerShortcuts())
                return false;
            if (showToast)
                ShowToast("配置已应用并保存");
            SetPanelStatus("已应用方案：" + _scheme.displayName, true);
            return true;
        }

        private void NewScheme()
        {
            int idx = 1;
            while (_schemes.Any(s => s.name.StartsWith("新方案") && s.name.EndsWith(idx.ToString()))) idx++;
            var ns = new Scheme { name = "新方案" + idx, displayName = "新方案 " + idx, plotStyle = _scheme.plotStyle, autosaveEnabled = _scheme.autosaveEnabled, autosaveInterval = _scheme.autosaveInterval, autosaveBackup = _scheme.autosaveBackup };
            foreach (var kv in _scheme.base_) ns.base_[kv.Key] = kv.Value;
            foreach (var l in _scheme.layers) ns.layers.Add(CloneLayer(l));
            _schemes.Add(ns);
            _scheme = ns;
            RefreshSchemeCombo();
            ApplyScheme();
            TrySavePanelState();
            ShowToast("已新建方案「" + ns.displayName + "」");
        }
        private void RefreshSchemeCombo()
        {
            SchemeSelect.Items.Clear();
            foreach (var s in _schemes) SchemeSelect.Items.Add(new ComboBoxItem { Content = s.displayName, Tag = s });
            SchemeSelect.SelectedIndex = _schemes.IndexOf(_scheme);
        }
        private void AddLayer()
        {
            int index = 1;
            var used = new HashSet<string>(
                _scheme.layers
                    .Select(static l => (l.Key ?? "").Trim())
                    .Where(static key => key.Length > 0),
                StringComparer.OrdinalIgnoreCase);
            while (used.Contains("L" + index)) index++;
            _scheme.layers.Add(new LayerRow { Key = "L" + index, Name = "LAYER-" + index, Color = "7", Desc = "新建图层", Dim = false, Fill = false });
            RenderLayerTable();
            ShowToast("已新增图层快捷键 L" + index);
        }
        private void ImportLayers()
        {
            AcAp.DocumentManager.ExecuteInApplicationContext(
                _ =>
                {
                    try
                    {
                        var doc = AcAp.DocumentManager.MdiActiveDocument;
                        if (doc == null)
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                SetPanelStatus("无活动图纸，无法导入图层。", false);
                                ShowToast("无活动图纸");
                            }));
                            return;
                        }

                        var imported = DrawingLayerImport.BuildLayerShortcutRowsFromCurrentDrawing(doc);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            var (added, skipped) = MergeImportedLayers(imported);
                            RenderLayerTable();
                            SetPanelStatus(
                                skipped > 0
                                    ? $"已导入 {added} 条图层，跳过 {skipped} 条同名图层。"
                                    : $"已导入 {added} 条图层。",
                                true);
                            ShowToast($"图层导入完成：{added} 条");
                        }));
                    }
                    catch (Exception ex)
                    {
                        C_toolsDiagnostics.LogNonFatal("集成面板导入图层失败", ex);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            SetPanelStatus("导入图层失败。", false);
                            ShowToast("导入图层失败");
                        }));
                    }
                },
                null);
        }

        // ===== 模态框 =====
        private (int Added, int Skipped) MergeImportedLayers(IEnumerable<CommandCatalogRow> rows)
        {
            var existing = new HashSet<string>(
                _scheme.layers.Select(static l => (l.Name ?? "").Trim()).Where(static name => name.Length > 0),
                StringComparer.OrdinalIgnoreCase);
            var added = 0;
            var skipped = 0;
            foreach (var row in rows)
            {
                var layerName = (row.LayerName ?? "").Trim();
                if (layerName.Length == 0)
                    continue;
                if (!existing.Add(layerName))
                {
                    skipped++;
                    continue;
                }

                _scheme.layers.Add(new LayerRow
                {
                    Key = "",
                    Name = layerName,
                    Color = (row.LayerColor ?? "").Trim(),
                    Linetype = (row.LayerLinetype ?? "").Trim(),
                    LineWeight = (row.LayerLineWeight ?? "").Trim(),
                    Desc = (row.Description ?? "").Trim(),
                    HatchStyleJson = (row.LayerHatchStyleJson ?? "").Trim(),
                    Dim = row.LayerRunDimensionWhenNoSelection && string.IsNullOrWhiteSpace(row.LayerHatchStyleJson),
                    Fill = !string.IsNullOrWhiteSpace(row.LayerHatchStyleJson)
                });
                added++;
            }

            return (added, skipped);
        }

        private bool TrySaveLayerShortcuts()
        {
            NormalizeScheme(_scheme);

            var invalid = _scheme.layers.FirstOrDefault(static row =>
            {
                var alias = (row.Key ?? "").Trim();
                var name = (row.Name ?? "").Trim();
                return alias.Length > 0 && name.Length == 0;
            });
            if (invalid != null)
            {
                SetPanelStatus($"图层快捷键 {invalid.Key} 缺少图层名称。", false);
                ShowToast("请先补全图层名称");
                return false;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in _scheme.layers)
            {
                var alias = CadPgpMerge.NormalizeAlias(row.Key ?? "");
                if (alias.Length == 0)
                    continue;
                if (!LayerAliasRules.IsValidGeneratedCommandAlias(alias, out var reason))
                {
                    SetPanelStatus($"图层快捷键 {alias} 无效：{reason}", false);
                    ShowToast($"图层快捷键无效：{alias}");
                    return false;
                }

                if (!seen.Add(alias))
                {
                    SetPanelStatus($"图层快捷键 {alias} 重复，未保存。", false);
                    ShowToast($"图层快捷键重复：{alias}");
                    return false;
                }
            }

            var entries = new List<LayerShortcutEntry>();
            foreach (var row in _scheme.layers)
            {
                NormalizeLayerRow(row);
                var alias = CadPgpMerge.NormalizeAlias(row.Key);
                var layerName = row.Name;
                if (alias.Length == 0 || layerName.Length == 0)
                    continue;
                entries.Add(new LayerShortcutEntry
                {
                    Alias = alias,
                    LayerName = layerName,
                    ColorIndex = LayerStyleHelper.TryParseAciColor(row.Color),
                    LinetypeName = string.IsNullOrWhiteSpace(row.Linetype) ? null : row.Linetype,
                    LineWeight = string.IsNullOrWhiteSpace(row.LineWeight) ? null : row.LineWeight,
                    Description = string.IsNullOrWhiteSpace(row.Desc) ? null : row.Desc,
                    RunDimensionWhenNoSelection = row.Dim && !row.Fill,
                    RunHatchWhenNoSelection = row.Fill,
                    HatchStyle = row.Fill
                        ? (string.IsNullOrWhiteSpace(row.HatchStyleJson) ? HatchStyleSnapshot.Defaults().ToJson() : row.HatchStyleJson)
                        : null
                });
            }

            try
            {
                LayerShortcutStore.Save(entries);
                var (count, skipped) = LayerLispShortcuts.EmitFromEntries(entries);
                var doc = AcAp.DocumentManager.MdiActiveDocument;
                if (doc != null)
                    LayerLispShortcuts.TryLoadInDocument(doc);

                var skippedText = skipped.Count > 0 ? $"，跳过 {skipped.Count} 条非法代号" : "";
                SetPanelStatus(
                    doc != null
                        ? $"已保存 {count} 条图层快捷键，并热加载到当前图纸{skippedText}。"
                        : $"已保存 {count} 条图层快捷键；当前无活动图纸，稍后会按需加载{skippedText}。",
                    true);
                return true;
            }
            catch (Exception ex)
            {
                C_toolsDiagnostics.LogNonFatal("集成面板保存图层快捷键失败", ex);
                SetPanelStatus("保存图层快捷键失败。", false);
                ShowToast("保存失败");
                return false;
            }
        }

        private bool SaveLayerShortcuts()
        {
            if (!TrySaveLayerShortcuts())
                return false;
            if (!TrySavePanelState())
            {
                ShowToast("方案配置保存失败");
                return false;
            }
            return true;
        }

        private Action<string?>? _modalConfirm;
        private void OpenSchemeModal(string title, string? msg, string? inputVal, string confirmText, bool danger, Action<string?> onConfirm)
        {
            ModalTitle.Text = title;
            bool hasInput = inputVal != null;
            ModalMsg.Text = msg ?? "";
            ModalMsg.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
            ModalInput.Text = inputVal ?? "";
            ModalInput.Visibility = hasInput ? Visibility.Visible : Visibility.Collapsed;
            ModalConfirm.Content = confirmText;
            ModalConfirm.Style = (Style)Resources[danger ? "BtnGhost" : "BtnPrimary"];
            if (danger) { ModalConfirm.Background = (Brush)Resources["Error"]; ModalConfirm.Foreground = (Brush)Resources["White"]; ModalConfirm.BorderBrush = (Brush)Resources["Error"]; }
            _modalConfirm = onConfirm;
            ModalOverlay.Visibility = Visibility.Visible;
            if (hasInput) { ModalInput.Focus(); ModalInput.SelectAll(); }
        }

        // ===== 数据视图 =====
        private static string GetCmdCategory(string cmd)
        {
            if (cmd.StartsWith("F_")) return "主工具集";
            if (cmd.StartsWith("V_")) return "系统配置";
            return "图块库";
        }
        private void RenderData()
        {
            StatCommands.Text = _statCommands.ToString();
            StatPlots.Text = _statPlots.ToString();
            StatItems.Text = _statItems.ToString();
            StatAvg.Text = _statAvg.ToString("0.0") + "s";

            // 分布条
            UsageBarsHost.Children.Clear();
            var counts = new Dictionary<string, int>();
            foreach (var e in _log)
            {
                var c = GetCmdCategory(e.cmd);
                counts[c] = counts.TryGetValue(c, out var current) ? current + 1 : 1;
            }
            var entries = counts.OrderByDescending(kv => kv.Value).Take(6).ToList();
            if (entries.Count == 0)
            {
                UsageBarsHost.Children.Add(new TextBlock { Text = "暂无数据", Foreground = (Brush)Resources["Text3"], FontSize = 12, Margin = new Thickness(0, 24, 0, 24), HorizontalAlignment = HorizontalAlignment.Center });
            }
            else
            {
                int max = entries[0].Value;
                foreach (var kv in entries)
                {
                    double pct = max == 0 ? 0 : Math.Round((double)kv.Value / max * 100);
                    var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                    var nm = new TextBlock { Text = kv.Key, Foreground = (Brush)Resources["Text2"], FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    Grid.SetColumn(nm, 0); row.Children.Add(nm);
                    var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = (Brush)Resources["BgSurface2"], VerticalAlignment = VerticalAlignment.Center };
                    var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = (Brush)Resources["Accent"], HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                    track.Child = fill;
                    Grid.SetColumn(track, 1); row.Children.Add(track);
                    var pctTb = new TextBlock { Text = kv.Value.ToString(), Foreground = (Brush)Resources["Text3"], FontSize = 11, FontFamily = new FontFamily("Consolas"), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(pctTb, 2); row.Children.Add(pctTb);
                    UsageBarsHost.Children.Add(row);
                    // 简单动画
                    var sb = new System.Windows.Media.Animation.DoubleAnimation { From = 0, To = pct, Duration = TimeSpan.FromMilliseconds(280), FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd };
                    fill.BeginAnimation(WidthProperty, sb);
                }
            }

            // 日志表
            LogHeaderHost.Children.Clear();
            LogBodyHost.Children.Clear();
            LogHeaderHost.Children.Add(MakeLogRow(true, null, "时间", "命令", "结果", "耗时"));
            if (_log.Count == 0) { LogEmpty.Visibility = Visibility.Visible; }
            else
            {
                LogEmpty.Visibility = Visibility.Collapsed;
                foreach (var e in _log.Take(10))
                    LogBodyHost.Children.Add(MakeLogRow(false, e, null, null, null, null));
            }
        }
        private Border MakeLogRow(bool isHeader, LogEntry e, string h0, string h1, string h2, string h3)
        {
            var b = new Border { Margin = new Thickness(8, 6, 8, 6), BorderBrush = (Brush)Resources["Border"], BorderThickness = new Thickness(0, 0, 0, 1) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            if (isHeader)
            {
                AddLogCell(g, h0, 0, true, true);
                AddLogCell(g, h1, 1, true, true);
                AddLogCell(g, h2, 2, true, false);
                AddLogCell(g, h3, 3, true, true);
            }
            else
            {
                AddLogCell(g, e.time, 0, false, true);
                AddLogCell(g, e.cmd, 1, false, true);
                AddLogCell(g, e.result, 2, false, false);
                AddLogCell(g, e.cost, 3, false, true);
            }
            b.Child = g;
            return b;
        }
        private void AddLogCell(Grid g, string text, int col, bool isHeader, bool mono)
        {
            var tb = new TextBlock { Text = text, FontSize = isHeader ? 11 : 12, VerticalAlignment = VerticalAlignment.Center };
            tb.Foreground = isHeader ? (Brush)Resources["Text3"] : (mono ? (Brush)Resources["Text2"] : (Brush)Resources["Text1"]);
            if (mono) tb.FontFamily = new FontFamily("Consolas");
            if (isHeader) tb.FontWeight = FontWeights.Medium;
            if (col == 3) tb.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(tb, col); g.Children.Add(tb);
        }

        // ===== Toast / 状态 =====
        private void ShowToast(string msg)
        {
            ToastMsg.Text = msg;
            Toast.Visibility = Visibility.Visible;
            _toastTimer.Stop(); _toastTimer.Start();
        }
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        public void OnHostShowing()
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            RefreshDynamicTheme();
            Activate();
        }

        public void OnHostHiding()
        {
        }
    }
}
