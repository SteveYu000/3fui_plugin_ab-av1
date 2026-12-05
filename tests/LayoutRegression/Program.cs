using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using FFmpegFreeUI.AbAv1;
using LakeUI;

// 仅检查控件几何布局，不改变 Windows 显示设置，不创建或启动编码任务。
internal static class Program
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string SamplePreset = """
        {
          "预设文件版本": 6,
          "视频参数_编码器_具体编码": "libsvtav1",
          "视频参数_编码器_编码预设": "5",
          "视频参数_色彩管理_像素格式": "yuv420p10le",
          "视频参数_质量控制_进阶参数集": "-svtav1-params tune=0:keyint=8s"
        }
        """;

    [STAThread]
    private static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    }

    private static void Run()
    {
        // 两个独立测试进程分别使用 100% 和实际显示器 DPI，不修改 Windows 设置。
        var hundredPercent = Environment.GetCommandLineArgs().Contains("--100");
        Application.SetHighDpiMode(hundredPercent ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
        CheckSearchArguments();
        CheckLayout();
    }

    private static void CheckLayout()
    {
        foreach (var size in new[] {new Size(980, 660), new Size(1280, 900), new Size(2040, 1300), new Size(780, 740), new Size(880, 620)})
        {
            using var page = new MainPanel();
            var sample = Field<UserControl>(page, "_sampleEncodePanel");
            var dpi = page.DeviceDpi;
            var scale = dpi / 96f;
            page.Size = new Size((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale));
            var tabs = Field<ModernTabControl>(page, "_tabControl");
            CheckPage(page, page, scale, dpi, size);
            CheckSearchPrecisionControls(page);
            // 同一实例反复跨过换行断点，确认不会累积缩放边距和按钮尺寸。
            for (var repeat = 0; repeat < 3; repeat++)
            {
                foreach (var alternate in new[] {new Size(780, 740), new Size(1280, 900), size})
                {
                    page.Size = new Size((int)Math.Round(alternate.Width * scale), (int)Math.Round(alternate.Height * scale));
                    CheckPage(page, page, scale, dpi, alternate);
                    tabs.SelectedIndex = 1;
                    CheckPage(page, sample, scale, dpi, alternate);
                    tabs.SelectedIndex = 0;
                }
            }
            tabs.SelectedIndex = 1;
            Layout(page);
            CheckPage(page, sample, scale, dpi, size);
            Require(!Walk(sample).OfType<ModernTextBox>().Any(editor => editor.ReadOnly && editor.MultiLine),
                "样本页应取消参数预览");
            var metric = Field<ModernComboBox>(sample, "_scoreMetric");
            metric.SelectedIndex = 1;
            Layout(page);
            Require(Field<Control>(sample, "_vmafModelRow").Height == 0, "XPSNR 应隐藏模型区域");
            metric.SelectedIndex = 0;
            Layout(page);
            CheckPage(page, sample, scale, dpi, size);
            page.Size = new Size((int)Math.Round(600 * scale), (int)Math.Round(660 * scale));
            CheckPage(page, sample, scale, dpi, new Size(600, 660));
            page.Size = new Size((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale));
            tabs.SelectedIndex = 0;
            var crfMetric = Field<ModernComboBox>(page, "_scoreMetric");
            crfMetric.SelectedIndex = 1;
            Layout(page);
            crfMetric.SelectedIndex = 0;
            Layout(page);
            CheckPage(page, page, scale, dpi, size);
            Console.WriteLine($"PASS DPI={dpi} logical={size.Width}x{size.Height}: 两页布局与评分指标切换");
        }
    }

    private static void CheckSearchArguments()
    {
        var profile = PresetProfile.LoadJson(SamplePreset);
        var search = new SearchSettings { VmafModel = " auto " };
        var args = profile.BuildSearchArgumentTemplate(search);
        Require(!args.Contains("--score-tolerance") && !args.Contains("--vmaf"), "默认容差与 Auto 模型采用 ab-av1 的默认行为");
        foreach (var (tolerance, expected) in new[] {(0d, "0"), (0.0001d, "0.0001")})
        {
            search.ScoreTolerance = tolerance;
            args = profile.BuildSearchArgumentTemplate(search);
            var index = args.IndexOf("--score-tolerance");
            Require(index >= 0 && args[index + 1] == expected, "容差必须保留 0 和小数精度");
        }
        search.Thorough = true;
        ExpectInvalidSearch(search);
        search.ScoreTolerance = null;
        Require(profile.BuildSearchArgumentTemplate(search).Contains("--thorough"), "留空容差时可启用彻底搜索");
        search.Thorough = false;
        foreach (var invalid in new[] {-1d, double.NaN, double.PositiveInfinity, double.MaxValue})
        {
            search.ScoreTolerance = invalid;
            ExpectInvalidSearch(search);
        }

        var sample = new SampleEncodeSettings { VmafModel = "Auto" };
        Require(!profile.BuildSampleEncodeArgumentTemplate(sample).Contains("--vmaf"), "样本编码的 Auto 也应由 ab-av1 处理");
        sample.VmafModel = "vmaf_v1.0.16_3d0h";
        args = profile.BuildSampleEncodeArgumentTemplate(sample);
        var modelIndex = args.IndexOf("--vmaf");
        Require(modelIndex >= 0 && args[modelIndex + 1] == "model=version=vmaf_v1.0.16_3d0h", "应支持手动指定新版模型");
    }

    private static void ExpectInvalidSearch(SearchSettings search)
    {
        try { search.Validate(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("应拒绝无效或冲突的分数容差");
    }

    private static void CheckSearchPrecisionControls(MainPanel page)
    {
        var tolerance = Field<ModernTextBox>(page, "_scoreTolerance");
        var thorough = Field<ModernCheckBox>(page, "_thorough");
        Require(thorough.BoxSize == 22 && thorough.BoxBorderRadius == 5 && thorough.BoxBorderSize == 0
            && thorough.BoxInnerPadding == 6 && thorough.BoxTextSpacing == 10
            && thorough.BoxCheckedBackColor == Color.OliveDrab
            && thorough.BoxUncheckedBackColor == Color.FromArgb(40, 220, 220, 220),
            "彻底搜索应采用原生时间设置的复选框样式");
        tolerance.Text = "0";
        Require(!thorough.Enabled && tolerance.Enabled, "填写容差后应禁用彻底搜索");
        tolerance.Text = "";
        Require(thorough.Enabled, "清空容差后应恢复彻底搜索");
        thorough.Checked = true;
        Require(!tolerance.Enabled && thorough.Enabled, "开启彻底搜索后应禁用分数容差");
        thorough.Checked = false;
        Require(tolerance.Enabled, "关闭彻底搜索后应恢复分数容差");
    }

    private static IEnumerable<Control> Walk(Control control)
    {
        yield return control;
        foreach (Control child in control.Controls)
        foreach (var nested in Walk(child)) yield return nested;
    }

    private static T Field<T>(object value, string name) => (T)value.GetType().GetField(name, PrivateInstance)!.GetValue(value)!;
    private static void Layout(Control root)
    {
        for (var pass = 0; pass < 4; pass++)
        foreach (var control in Walk(root).ToArray()) control.PerformLayout();
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckPage(MainPanel root, UserControl page, float scale, int dpi, Size size)
    {
        Layout(root);
        var button = Field<ModernButton>(page, "_addFilesButton");
        var metric = Field<ModernComboBox>(page, "_scoreMetric");
        var model = Field<ModernComboBox>(page, "_vmafModel");
        var start = Field<ModernButton>(page, "_startButton");
        var list = Field<UltraDetailListView>(page, "_fileList");
        var editor = Field<ModernTextBox>(page, page is MainPanel ? "_targetScore" : "_crf");
        RequireInfoIconFits(model.Parent!.Controls.OfType<HtmlColorLabel>().Single(label => label.Text == "VMAF 模型"),
            scale);
        Require(Math.Abs(button.Height / scale - 32) <= 2, $"任务按钮高度异常: {button.Size} DPI={dpi}");
        Require(Math.Abs(button.Width / scale - 100) <= 2, $"任务按钮宽度异常: {button.Size} DPI={dpi}");
        Require(Math.Abs(editor.Height / scale - 32) <= 2, $"输入框高度异常: {editor.Size} DPI={dpi}");
        Require(Math.Abs(metric.Height / scale - 32) <= 2, $"下拉框高度异常: {metric.Size} DPI={dpi}");
        Require(Math.Abs(model.Height / scale - 32) <= 2, $"模型框高度异常: {model.Size} DPI={dpi}");
        var expectedStartHeight = page is MainPanel ? 36 : 32;
        Require(Math.Abs(start.Height / scale - expectedStartHeight) <= 2, $"开始按钮高度异常: {start.Size} DPI={dpi}");
        Require(list.Height / scale >= 64, $"任务列表可用高度不足: {list.Size} DPI={dpi} logical={size}");
        foreach (var control in new Control[] {button, metric, editor, model, start, list})
        {
            for (var current = control; current.Parent != null && current != page; current = current.Parent)
            {
                Require(current.Bounds.Right <= current.Parent.ClientSize.Width + 2, $"控件越过父容器右边界: {control.GetType().Name} {current.Bounds} parent={current.Parent.Size} DPI={dpi}");
                Require(current.Bounds.Bottom <= current.Parent.ClientSize.Height + 2, $"控件越过父容器底边界: {control.GetType().Name} {current.Bounds} parent={current.Parent.Size} DPI={dpi}");
            }
        }
        Require(list.Columns.Sum(column => column.Width) <= list.Width, $"列表列宽溢出: DPI={dpi}");
        if (page is MainPanel)
        {
            var tolerance = Field<ModernTextBox>(page, "_scoreTolerance");
            var thorough = Field<ModernCheckBox>(page, "_thorough");
            RequireInfoIconFits(tolerance.Parent!.Controls.OfType<HtmlColorLabel>().Single(), scale);
            var checkboxBounds = BoundsInPage(thorough, page);
            var toleranceBounds = BoundsInPage(tolerance, page);
            Require(Math.Abs(checkboxBounds.Top + checkboxBounds.Height / 2 - toleranceBounds.Top - toleranceBounds.Height / 2) <= 2,
                "彻底搜索应与分数容差输入框垂直对齐");
            var parameters = Field<Control>(page, "_searchParametersLayout");
            var rowCount = (int)parameters.GetType().GetProperty("RowCount")!.GetValue(parameters)!;
            Require(rowCount == (parameters.Width / scale < 840 ? 2 : 1), $"参数换行断点不一致: DPI={dpi}");
        }
        else
        {
            CheckModelRow(page, model, scale);
            var fileActions = new[] {"_addFilesButton", "_removeButton"};
            var queueActions = new[] {"_startButton", "_pauseResumeButton", "_stopButton", "_resetButton"};
            CheckButtonGroup(page, fileActions);
            CheckButtonGroup(page, queueActions);
            var firstFile = BoundsInPage(button, page);
            var lastFile = BoundsInPage(Field<ModernButton>(page, "_removeButton"), page);
            var firstQueue = BoundsInPage(start, page);
            Require(page.ClientSize.Width / scale >= 588
                ? firstQueue.Top == firstFile.Top && firstQueue.Left > lastFile.Right
                : firstQueue.Top > firstFile.Bottom && firstQueue.Left == firstFile.Left,
                $"任务工具栏分组或换行异常: DPI={dpi} logical={size}");
        }
    }

    private static void CheckModelRow(Control page, ModernComboBox model, float scale)
    {
        var row = model.Parent!;
        var widgets = row.Controls.Cast<Control>().OrderBy(control => control.Left).ToArray();
        var centerY = model.Top + model.Height / 2;
        Require(widgets.Length == 5 && widgets.All(control =>
            Math.Abs(control.Top + control.Height / 2 - centerY) <= 1 && control.Right <= row.ClientSize.Width),
            "模型标题、下拉框、两枚按钮和状态应在同一行内完整显示");
        var modelTextWidth = D3D_TextInterop.MeasureWidth("Auto", model.Font, scale);
        var modelContentWidth = model.Width - model.Padding.Horizontal - model.Height;
        Require(modelContentWidth >= modelTextWidth, $"模型下拉框应完整显示 Auto: {modelContentWidth} < {modelTextWidth}");
        Require(row.Width == page.ClientSize.Width, "模型整行应使用页面宽度");
        var status = Field<HtmlColorLabel>(page, "_vmafModelStatus");
        Require(D3D_TextInterop.MeasureWidth("发现 17 个 · ffmpeg.exe", status.Font, scale) <=
            status.Width - status.Padding.Horizontal, "扫描结果与 FFmpeg 文件名应完整显示");
        foreach (var button in Walk(page).OfType<ModernButton>())
        {
            var textWidth = D3D_TextInterop.MeasureWidth(button.Text, button.Font, scale);
            var availableWidth = button.Width - button.Padding.Horizontal - 2 * button.BorderRadius * scale;
            Require(textWidth <= availableWidth, $"按钮文字可用宽度不足: {button.Text}, {textWidth} > {availableWidth}");
        }
    }

    private static void RequireInfoIconFits(HtmlColorLabel label, float scale)
    {
        var fontSize = D3D_D2DInterop.GetDWriteFontSizePx(label.Font, scale);
        var iconSize = Math.Round(D3D_TextInterop.MeasureLineHeight(label.Font, scale) * label.InfoIconSizeRatio);
        Require(Math.Abs(iconSize - fontSize) <= 1, $"提示图标应跟随文字字号: {label.Text}");
        Require(D3D_TextInterop.MeasureWidth(label.Text, label.Font, scale) + iconSize + label.InfoIconTextGap * scale
            <= label.Width - label.Padding.Horizontal, $"提示图标不应换行: {label.Text}");
    }

    private static void CheckButtonGroup(Control page, string[] names)
    {
        var previous = BoundsInPage(Field<ModernButton>(page, names[0]), page);
        foreach (var name in names.Skip(1))
        {
            var current = BoundsInPage(Field<ModernButton>(page, name), page);
            Require(current.Left > previous.Right && current.Top == previous.Top, $"任务按钮重叠或错位: {name}");
            previous = current;
        }
    }

    private static Rectangle BoundsInPage(Control control, Control page)
    {
        var bounds = control.Bounds;
        for (var parent = control.Parent; parent != null && parent != page; parent = parent.Parent)
            bounds.Offset(parent.Location);
        return bounds;
    }
}
