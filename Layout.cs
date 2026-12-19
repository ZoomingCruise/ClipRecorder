using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using Microsoft.Win32;

namespace QingLuYin;

internal partial class RecorderWindow:Window
{
    private static SolidColorBrush ColorOf(string value)=>new((Color)ColorConverter.ConvertFromString(value));
    private Brush C(string key)=>(Brush)FindResource(key);
    private bool dark;
    private void Theme(bool value)
    {
        dark=value;
        foreach (var (key,light,night) in new[]{
            ("Ink","#191B1F","#F6F7F8"),("Muted","#5B6068","#C0C6CE"),("Accent","#0067C0","#60CDFF"),("On","#FFFFFF","#0D1A21"),
            ("Card","#CEFFFFFF","#10FFFFFF"),("Line","#190D1B2B","#22FFFFFF"),("Button","#FEFEFE","#15FFFFFF"),("Hover","#10141A26","#18FFFFFF"),
            ("Press","#22141A26","#2AFFFFFF"),("Red","#C42B1C","#FF8980"),("Panel","#F9FAFB","#303237"),("Bottom","#F1F3F7","#282A2E"),
            ("Track","#DEE4EB","#505760"),("Link","#005FB8","#72D3FF"),("Ghost","#828890","#BBC3CB")})
            Resources[key]=ColorOf(value?night:light);
        root.Background=Background=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,1),
            GradientStops={
            new GradientStop(ColorOf(value?"#222A36":"#F4F8FC").Color,0),
            new GradientStop(ColorOf(value?"#22262C":"#F9FAFC").Color,.5),
            new GradientStop(ColorOf(value?"#242B37":"#EEF3FA").Color,1)}};
        foreach(var view in new[]{wave,preview,micMeter,pcMeter}) {view.Dark=value;view.InvalidateVisual();}
        if(themeButton!=null)themeButton.Content=Symbol(value?"\uE706":"\uE708",15);
    }
    private static void Paint(FrameworkElement element,DependencyProperty prop,string key)=>element.SetResourceReference(prop,key);
    private static Thickness Gap(double top=0,double left=0,double bottom=0,double right=0)=>new(left,top,right,bottom);
    private static TextBlock T(string text,double size=14,string brush="Ink",bool bold=false)
    {
        var t=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis};
        Paint(t,TextBlock.ForegroundProperty,brush);return t;
    }
    private static TextBlock Symbol(string glyph,double size=18,string key="Ink")
    {
        var t=T(glyph,size,key);t.FontFamily=new FontFamily("Segoe MDL2 Assets");
        t.HorizontalAlignment=HorizontalAlignment.Center;t.TextTrimming=TextTrimming.None;return t;
    }
    private static StackPanel Stack(bool horizontal,params UIElement[] items)
    {
        var p=new StackPanel{Orientation=horizontal?Orientation.Horizontal:Orientation.Vertical,
            VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in items)p.Children.Add(item);
        return p;
    }
    private static Grid Row(params (double width,UIElement item)[] cells)
    {
        var grid=new Grid();
        foreach(var (width,item) in cells)
        {
            Grid.SetColumn(item,grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new(){Width=width<0?GridLength.Auto:width==0?new(1,GridUnitType.Star):new(width)});
            grid.Children.Add(item);
        }
        return grid;
    }
    private static Border Card(UIElement child,string bg="Card",double radius=6)
    {
        var b=new Border{CornerRadius=new(radius),Child=child,BorderThickness=new(1)};
        Paint(b,Border.BackgroundProperty,bg);Paint(b,Border.BorderBrushProperty,"Line");return b;
    }
    private static Border Rule()
    {
        var b=new Border{Height=1};Paint(b,Border.BackgroundProperty,"Line");return b;
    }
    private static Button ButtonOf(string title,object content,Action click,bool primary=false,bool quiet=false)
    {
        var b=new Button{Content=content,SnapsToDevicePixels=true};
        AutomationProperties.SetName(b,title);
        if(quiet){b.Padding=new(0);b.BorderThickness=new(0);b.Background=Brushes.Transparent;}
        if(primary){Paint(b,Control.BackgroundProperty,"Accent");Paint(b,Control.ForegroundProperty,"On");}
        b.Click+=(_,_)=>click();return b;
    }
    private static StackPanel Caption(string glyph,string title,bool primary)
    {
        if(glyph=="\uE7C8")
        {
            var ring=new Grid{Width=19,Height=19,Margin=Gap(0,0,0,9)};
            var edge=new Ellipse{StrokeThickness=1.5};Paint(edge,Shape.StrokeProperty,"On");
            var disc=new Ellipse{Width=10,Height=10};Paint(disc,Shape.FillProperty,"On");
            ring.Children.Add(edge);ring.Children.Add(disc);
            return Stack(true,ring,T(title,15,"On"));
        }
        var ico=Symbol(glyph,17,primary?"On":"Ink");ico.Margin=Gap(0,0,0,9);
        return Stack(true,ico,T(title,14,primary?"On":"Ink"));
    }
    private static void Keys(StackPanel panel,string text)
    {
        panel.Children.Clear();
        if(text=="已停用"){panel.Children.Add(T(text,13,"Muted"));return;}
        foreach(string key in text.Split(" + "))
        {
            if(panel.Children.Count>0)panel.Children.Add(T(" + ",12,"Muted"));
            var label=T(key,13,"Ink",true);label.HorizontalAlignment=HorizontalAlignment.Center;
            var border=Card(label,"Panel",4);border.Height=25;border.MinWidth=27;
            border.Padding=new(6,0,6,0);border.BorderThickness=new(1,1,1,2);panel.Children.Add(border);
        }
    }
    private readonly TextBlock stateText=T("准备就绪",14,"Muted"),timerText=T("00:00:00",56),hint=T("",13,"Muted"),sourceHint=T("可多选",12,"Muted"),
        micName=T("",12,"Muted"),outputName=T("",12,"Muted"),hotHint=T("",12,"Muted"),hoursText=T("1 小时"),
        fileName=T("",15,"Ink",true),meta=T("",13,"Muted"),until=T("",13),elapsed=T("00:00",12,"Muted"),total=T("",12,"Muted"),
        doneTitle=T("已复制到剪贴板",24,"Ink",true);
    private readonly Ellipse dot=new(){Width=8,Height=8,Margin=new(0,1,8,0)};
    private readonly CheckBox mic=new(),pc=new();
    private readonly Graph wave=new(),preview=new(){Preview=true},micMeter=new(){Meter=true},pcMeter=new(){Meter=true};
    private readonly StackPanel hotKeys=Stack(true),againKeys=Stack(true),paste=Stack(true);
    private readonly Grid root=new(),normal=new(),overlay=new();
    private StackPanel ready=null!,done=null!;
    private StackPanel normalTip=null!;
    private Button returnToClip=null!;
    private Button start=null!,stop=null!,pause=null!,micSelect=null!,outputSelect=null!,repeat=null!,fresh=null!,
        play=null!,hotButton=null!,retentionButton=null!,againHint=null!,themeButton=null!,expand=null!,amend=null!;
    private Border titleStatus=null!;
    private void Build()
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Styles.xaml",UriKind.Relative)});
        Title="轻录音";Width=MinWidth=480;Height=Math.Min(698,SystemParameters.WorkArea.Height-8);MinHeight=Math.Min(580,Height);
        ShowInTaskbar=false;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Icon=BitmapFrame.Create(new Uri("pack://application:,,,/Recorder.ico"));
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=14;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=32,CornerRadius=new(8),GlassFrameThickness=new(0),ResizeBorderThickness=new(5),UseAeroCaptionButtons=false});
        normal.RowDefinitions.Add(new(){Height=new GridLength(32)});normal.RowDefinitions.Add(new());
        normal.Children.Add(Titlebar());
        ready=BuildReady();done=BuildDone();screenPage=BuildScreen();
        tabs=BuildTabs();
        var pages=Stack(false,tabs,ready,screenPage,liveVideo,done);
        pages.Width=432;
        var fit=new Viewbox{Child=pages,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Margin=new(8)};
        Grid.SetRow(fit,1);normal.Children.Add(fit);
        done.Visibility=Visibility.Collapsed;
        overlay.Visibility=Visibility.Collapsed;
        overlay.Background=ColorOf("#48000000");
        WindowChrome.SetIsHitTestVisibleInChrome(overlay,true);
        root.Children.Add(normal);root.Children.Add(overlay);
        Content=root;
        Theme(settings.Dark??((int?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0));
        StateChanged+=(_,_)=>{
            bool max=WindowState==WindowState.Maximized;
            root.Margin=max?new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4):new(0);
            expand.Content=Symbol(max?"\uE923":"\uE922",10);
        };
    }
    private Grid Titlebar()
    {
        var image=new Image{Source=Icon,Width=17,Height=17,Margin=new(16,0,10,0)};
        var title=Stack(true,image,T("轻录音",12));title.HorizontalAlignment=HorizontalAlignment.Left;
        titleStatus=new Border{Child=title};
        Button Chrome(string title,string glyph,Action action,int width=46)
        {
            var b=ButtonOf(title,Symbol(glyph,width==46?10:15),action,quiet:true);
            b.Height=32;b.Width=width;b.ToolTip=title;b.Focusable=false;WindowChrome.SetIsHitTestVisibleInChrome(b,true);return b;
        }
        var exit=Chrome("关闭到托盘","\uE8BB",Close);
        exit.MouseEnter+=(_,_)=>{exit.Background=ColorOf("#C42B1C");exit.Content=Symbol("\uE8BB",10);((TextBlock)exit.Content).Foreground=Brushes.White;};
        exit.MouseLeave+=(_,_)=>{exit.Background=Brushes.Transparent;exit.Content=Symbol("\uE8BB",10);};
        themeButton=Chrome("切换浅色或深色模式","\uE708",()=>{Theme(!dark);settings.Dark=dark;Refresh();Save();},38);
        expand=Chrome("最大化或还原","\uE922",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        return Row((0,titleStatus),(-1,themeButton),(-1,Chrome("最小化到托盘","\uE921",()=>{
            if(TrayAvailable)HideToTray();else WindowState=WindowState.Minimized;
        })),(-1,expand),(-1,exit));
    }

    private UIElement SourceRow(bool isMic)
    {
        var cb=isMic?mic:pc;var name=isMic?micName:outputName;
        string title=isMic?"麦克风":"电脑声音";
        AutomationProperties.SetName(cb,title);name.Margin=Gap(3);
        var labels=Stack(false,T(title),name);labels.Margin=Gap(0,12);
        cb.Content=Row((22,Symbol(isMic?"\uE720":"\uE767",19)),(0,labels));
        cb.IsChecked=isMic?settings.Mic:settings.Desktop;
        cb.Click+=(_,_)=>{settings.Mic=mic.IsChecked==true;settings.Desktop=pc.IsChecked==true;Save();Refresh();};
        var pick=ButtonOf("选择"+title,Symbol("\uE70D",12),()=>Devices(isMic),quiet:true);
        pick.Height=32;pick.Width=32;pick.ToolTip="选择"+title;
        if(isMic)micSelect=pick;else outputSelect=pick;
        Graph g=isMic?micMeter:pcMeter;g.Margin=new(9,0,12,0);
        var row=Row((0,cb),(102,g),(32,pick));row.Margin=new(16,0,10,0);row.Height=60;
        return row;
    }
    private Button Preference(string title,string glyph,TextBlock help,UIElement value,Action open)
    {
        help.Margin=Gap(3);
        var caption=Stack(false,T(title),help);caption.Margin=new(13,0,6,0);
        var row=Row((22,Symbol(glyph,19)),(0,caption),(-1,value),(36,Symbol("\uE76C",12)));
        row.Margin=new(16,0,8,0);
        var b=ButtonOf(title,row,open,quiet:true);b.Height=54;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;return b;
    }
    private StackPanel BuildReady()
    {
        var status=Stack(true,dot,stateText);status.HorizontalAlignment=HorizontalAlignment.Center;status.Height=20;
        timerText.HorizontalAlignment=HorizontalAlignment.Center;timerText.FontWeight=FontWeights.Light;
        timerText.FontFamily=new FontFamily("Segoe UI Light");timerText.Margin=Gap(0);timerText.LineHeight=72;
        TextOptions.SetTextFormattingMode(timerText,TextFormattingMode.Ideal);
        wave.Height=62;wave.Margin=new(4,6,4,16);
        start=ButtonOf("开始录音",Caption("\uE7C8","开始录音",true),Toggle,true);start.Width=176;
        pause=ButtonOf("暂停",Caption("\uE769","暂停",false),Pause);pause.Width=110;pause.Margin=Gap(0,0,0,12);
        stop=ButtonOf("停止并复制",Caption("\uE71A","停止并复制",true),Toggle,true);stop.Width=149;
        var actions=Stack(true,start,pause,stop);actions.HorizontalAlignment=HorizontalAlignment.Center;
        var tip=Stack(true,Symbol("\uE77F",14,"Muted"),hint);tip.Height=20;tip.HorizontalAlignment=HorizontalAlignment.Center;tip.Margin=Gap(10);hint.Margin=Gap(0,6);
        normalTip=tip;
        returnToClip=Link("返回上次录音",RestoreWindow);
        returnToClip.HorizontalAlignment=HorizontalAlignment.Center;
        sourceHint.Margin=Gap(0,10);
        var heading=Stack(true,T("录音来源",14,"Ink",true),sourceHint);heading.Height=20;heading.Margin=Gap(18,0,8);
        var sources=Card(Stack(false,SourceRow(true),Rule(),SourceRow(false)));
        hotButton=Preference("录音快捷键","\uE765",hotHint,hotKeys,EditKey);
        retentionButton=Preference("文件保留时间","\uE823",T("到期后自动删除临时文件",12,"Muted"),hoursText,()=>EditTime(false));
        var prefs=Card(Stack(false,hotButton,Rule(),retentionButton,Rule(),FolderRow(false)));prefs.Margin=Gap(8);
        return Stack(false,status,timerText,wave,actions,tip,returnToClip,heading,sources,prefs);
    }

    private StackPanel BuildDone()
    {
        var emblem=new Grid{Height=108,Width=108};
        foreach(var (diameter,brush) in new[]{(106,"#1011BB80"),(90,"#2016BF8D"),(70,"#00AD72")})
        {
            Brush fill=diameter==70?new LinearGradientBrush(ColorOf("#47D8A0").Color,ColorOf("#008454").Color,74):ColorOf(brush);
            emblem.Children.Add(new Ellipse{Height=diameter,Width=diameter,Fill=fill});
        }
        var tick=Symbol("\uE73E",34);tick.Foreground=Brushes.White;tick.FontWeight=FontWeights.Bold;emblem.Children.Add(tick);
        doneTitle.HorizontalAlignment=HorizontalAlignment.Center;doneTitle.Margin=Gap(14,0,9);
        paste.HorizontalAlignment=HorizontalAlignment.Center;
        var keys=Stack(true);Keys(keys,"Ctrl + V");paste.Children.Add(T("按  ",14,"Muted"));paste.Children.Add(keys);paste.Children.Add(pasteSuffix);
        fileSymbol=Symbol("\uE8D6",32,"Accent");
        var file=fileSymbol;
        meta.Margin=Gap(4);
        var desc=Stack(false,fileName,meta);desc.Margin=Gap(0,12);
        desc.ToolTip="打开文件夹";desc.Cursor=Cursors.Hand;
        desc.MouseLeftButtonUp+=(_,_)=>{if(clip!=null)OpenPath(System.IO.Path.GetDirectoryName(clip.Path)!);};
        var header=Row((42,file),(0,desc));header.Margin=new(19,14,20,12);
        play=ButtonOf("播放",Symbol("\uE768",18,"On"),Play,true);play.Width=40;play.VerticalAlignment=VerticalAlignment.Top;
        play.Clip=new EllipseGeometry(new Point(20,20),20,20);
        preview.Height=40;preview.Cursor=Cursors.Hand;preview.MouseLeftButtonDown+=(_,e)=>Seek(e.GetPosition(preview).X/preview.ActualWidth);
        var stamps=Row((0,elapsed),(-1,total));stamps.Margin=Gap(5);
        var track=Stack(false,preview,stamps);track.Margin=Gap(0,16);
        var controls=Row((40,play),(0,track));controls.Margin=new(22,10,22,20);
        amend=ButtonOf("更改保留时间",T("更改",13,"Link"),()=>EditTime(true),quiet:true);amend.Width=48;amend.Height=32;
        until.Margin=Gap(0,9);
        var expires=Row((18,Symbol("\uE823",16)),(0,until),(-1,amend));
        expires.Height=54;expires.Margin=new(22,0,12,0);
        audioControls=controls;
        movieControls=BuildMoviePlayer();
        var fileCard=Card(Stack(false,movieControls,header,controls,Rule(),expires));fileCard.Margin=Gap(16,0,16);
        repeat=ButtonOf("再次复制",Caption("\uE8C8","再次复制",false),()=>CopyAgain());repeat.Margin=Gap(0,0,0,6);
        fresh=ButtonOf("新录音",Caption("\uE710","新录音",true),Ready,true);fresh.Margin=Gap(0,6);
        againHint=ButtonOf("更改录音快捷键",Stack(true,T("按  ",13,"Muted"),againKeys,T("  直接开始下一条录音",13,"Muted")),EditKey,quiet:true);
        againHint.Height=30;againHint.HorizontalAlignment=HorizontalAlignment.Center;againHint.Margin=Gap(11);
        var buttons=Row((0,repeat),(0,fresh));
        return Stack(false,emblem,doneTitle,paste,fileCard,buttons,againHint,resultInfo);
    }
}
