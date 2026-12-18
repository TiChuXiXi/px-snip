// 内置主题控件模板，不从文件、工程或网络加载 XAML。
static partial class Px
{
    static readonly Dictionary<string, ControlTemplate> cache = new();
    // 安装当前主题的竖向滚动条资源，横向和高对比度保留系统默认模板。
    static void ThemeScroll(Window window)
    {
        var type = typeof(System.Windows.Controls.Primitives.ScrollBar);
        if (SystemParameters.HighContrast)
        {
            window.Resources.Remove(type);
            return;
        }
        var style = new Style(type);
        var vertical = new Trigger { Property = System.Windows.Controls.Primitives.ScrollBar.OrientationProperty,
                                     Value = Orientation.Vertical };
        vertical.Setters.Add(new Setter(Control.TemplateProperty, Skin("ScrollBar")));
        style.Triggers.Add(vertical);
        window.Resources[type] = style;
    }
    // 按控件类型和当前色板缓存样式。解析前全部颜色由 Color 格式化为十六进制。
    static ControlTemplate Skin(string type)
    {
        string key = type + Ink + Edge + Pane + Accent + Soft + cfg.Roundness;
        if (cache.TryGetValue(key, out var template))
            return template;
        const string scroll = @"<!-- 只替换竖向轨道，保留标准 Track 拖动与翻页语义 -->
          <Grid Width='14' Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
              <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
              <Track.Thumb><Thumb MinHeight='26'><Thumb.Template><ControlTemplate TargetType='Thumb'>
                <Grid Background='Transparent'><Border x:Name='bar' CornerRadius='4' Width='6' Background='$ink' Opacity='.32'/></Grid>
                <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bar' Property='Opacity' Value='.62'/></Trigger></ControlTemplate.Triggers>
              </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
            </Track>
          </Grid>";
        const string input = @"<!-- PART_ContentHost 保留输入法、选中、撤销和辅助功能支持 -->
          <Border x:Name='field' CornerRadius='7' Background='{TemplateBinding Background}' BorderThickness='1' BorderBrush='$edge'>
            <ScrollViewer x:Name='PART_ContentHost' Focusable='False'/>
          </Border>
          <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='field' Property='BorderBrush' Value='$accent'/></Trigger></ControlTemplate.Triggers>";
        const string slider = @"<!-- 进度条与圆形拖柄 -->
        <Grid VerticalAlignment='Center' Height='22'>
         <Border Height='5' CornerRadius='3' Background='$track'/>
         <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'>
           <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Margin='0,0,-8,0' Height='5' Background='$accent' CornerRadius='3'/></Grid></ControlTemplate></RepeatButton.Template>
          </RepeatButton></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb Width='16' Height='16'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='White' Stroke='$accent' StrokeThickness='2.4'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
         </Track>
        </Grid>";
        const string combo = @"<!-- 保持原生下拉键盘语义，外框和弹出层使用主题色 -->
        <Grid>
          <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
           <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
            <Border Background='$paper' BorderBrush='$edge' BorderThickness='1' CornerRadius='7'>
             <Path Data='M0 0 L4 4 L8 0' Stroke='$ink' StrokeThickness='1.5' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,11,0'/>
            </Border>
           </ControlTemplate></ToggleButton.Template>
          </ToggleButton>
          <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' Margin='10,0,26,0' VerticalAlignment='Center'/>
          <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False'>
           <Border MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' CornerRadius='7' Padding='3' Background='$paper' BorderBrush='$edge' BorderThickness='1'>
            <ScrollViewer MaxHeight='310'><ItemsPresenter/></ScrollViewer>
           </Border>
          </Popup>
        </Grid>";
        string s = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                   "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='" + type + "'>" +
                   (type == "ScrollBar" ? scroll
                    : type == "TextBox" ? input
                    : type == "Slider"  ? slider
                                        : combo) +
                   "</ControlTemplate>";
        s = s.Replace("CornerRadius='7'", "CornerRadius='" + Corners(7).ToString(CultureInfo.InvariantCulture) + "'");
        s = s.Replace("$accent", Col(Accent).ToString())
                .Replace("$paper", Pane)
                .Replace("$edge", Edge)
                .Replace("$ink", Ink)
                .Replace("$track", Dark  ? "#515064"
                                   : Sky ? "#D6E5FC"
                                         : "#DFD9F5");
        if (cache.Count > 48)
            cache.Clear();
        return cache[key] = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(s);
    }
}
