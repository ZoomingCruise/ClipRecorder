using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingLuYin;

internal partial class RecorderWindow
{
    private VideoSettings Video=>settings.GetScreen();
    private bool videoTab;
    private StackPanel screenPage=null!,tabs=null!;
    private readonly Button[] tabButtons=new Button[2],modes=new Button[3];
    private readonly TextBlock screenAudioHint=T("",12,"Muted"),qualityValue=T("",13,"Muted"),
        videoHours=T("",13,"Muted"),screenMicName=T("",12,"Muted"),screenPcName=T("",12,"Muted");
    private readonly CheckBox videoMic=new(),videoPc=new();
    private readonly StackPanel keyChips=Stack(true);
    private Button screenMicSelect=null!,screenPcSelect=null!,pointerSwitch=null!,recordScreen=null!,screenBack=null!,videoKeyButton=null!;
    private StackPanel liveVideo=null!,videoTip=null!;
    private readonly TextBlock videoClock=T("00:00:00",43),videoStatus=T("",14,"Muted"),liveDescription=T("",13,"Muted");
    private Button videoPause=null!,videoStop=null!;

    private StackPanel BuildTabs()
    {
        for(int i=0;i<2;i++)
        {
            bool isScreen=i==1;
            tabButtons[i]=ButtonOf(isScreen?"录屏":"录音","",()=>{
                if(session!=null||busy)return;
                videoTab=isScreen;RefreshDevices();Refresh();
            },quiet:true);
            tabButtons[i].Width=112;tabButtons[i].Height=40;
        }
        var group=Stack(true,tabButtons[0],tabButtons[1]);group.HorizontalAlignment=HorizontalAlignment.Center;
        group.Margin=Gap(0,0,15);
        return group;
    }
    private StackPanel BuildScreen()
    {
        var tiles=Row((0,new Border()),(9,new Border()),(0,new Border()),(9,new Border()),(0,new Border()));
        for(int i=0;i<3;i++)
        {
            int index=i;
            var button=ButtonOf(new[]{"选区域","录整屏","录窗口"}[i],"",()=>{
                Video.Kind=(CaptureKind)index;Save();Refresh();
            });
            button.Height=84;button.Padding=new(0);modes[i]=button;
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.VerticalContentAlignment=VerticalAlignment.Stretch;
            Grid.SetColumn(button,2*i);tiles.Children.Add(button);
        }
        var range=T("录制范围",14,"Ink",true);range.Margin=Gap(0,0,9);
        var heading=Stack(true,T("声音来源",14,"Ink",true),screenAudioHint);
        screenAudioHint.Margin=Gap(0,9);heading.Margin=Gap(17,0,9);
        Grid Sound(bool input)
        {
            var cb=input?videoMic:videoPc;
            var text=input?screenMicName:screenPcName;
            string title=input?"麦克风":"电脑声音";
            var label=T(title);label.Margin=Gap(0,11);
            cb.Content=Stack(true,Symbol(input?"\uE720":"\uE767",17),label);
            AutomationProperties.SetName(cb,title);
            cb.Click+=(_,_)=>{
                Video.Mic=videoMic.IsChecked==true;Video.Desktop=videoPc.IsChecked==true;Save();Refresh();
            };
            var pick=ButtonOf("选择"+title,Symbol("\uE70D",12),()=>Devices(input,true),quiet:true);
            pick.Width=32;pick.Height=32;pick.ToolTip="选择"+title;
            if(input)screenMicSelect=pick;else screenPcSelect=pick;
            text.TextAlignment=TextAlignment.Right;text.Margin=Gap(0,0,0,9);
            var row=Row((156,cb),(0,text),(32,pick));row.Margin=new(16,0,10,0);row.Height=51;
            return row;
        }
        var sources=Card(Stack(false,Sound(true),Rule(),Sound(false)));
        pointerSwitch=ButtonOf("录制鼠标指针","",()=>{Video.Cursor=!Video.Cursor;Save();Refresh();},quiet:true);
        pointerSwitch.Height=46;pointerSwitch.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        Button Setting(string title,string icon,UIElement value,Action open)
        {
            var cells=Row((29,Symbol(icon,17)),(0,T(title)),(-1,value),(30,Symbol("\uE76C",12)));
            cells.Margin=new(16,0,7,0);
            var b=ButtonOf(title,cells,open,quiet:true);b.Height=44;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            return b;
        }
        videoKeyButton=Setting("录屏快捷键","\uE765",keyChips,EditScreenKey);
        var prefs=Card(Stack(false,videoKeyButton,Rule(),Setting("视频画质","\uE7F4",qualityValue,EditQuality),
            Rule(),Setting("文件保留时间","\uE823",videoHours,()=>EditTime(false)),Rule(),FolderRow(true)));
        recordScreen=ButtonOf("开始录屏",Caption("\uE7C8","开始录屏",true),ChooseScreen,true);
        recordScreen.Width=194;recordScreen.Margin=Gap(18);
        videoTip=Stack(true,Symbol("\uE77F",14,"Muted"),T("  录屏结束后，MP4 文件将自动复制到剪贴板",12,"Muted"));
        videoTip.Margin=Gap(10);videoTip.HorizontalAlignment=HorizontalAlignment.Center;
        screenBack=Link("返回上次录制",RestoreWindow);
        screenBack.HorizontalAlignment=HorizontalAlignment.Center;
        videoPause=ButtonOf("暂停或继续录屏","",Pause);
        videoStop=ButtonOf("停止录屏并复制",Caption("\uE71A","停止并复制",true),Toggle,true);
        videoPause.Width=116;videoStop.Width=156;videoStop.Margin=Gap(0,12);
        videoClock.Margin=Gap(12,0,12);liveDescription.Margin=Gap(0,0,25);
        liveVideo=Stack(false,videoStatus,videoClock,liveDescription,Stack(true,videoPause,videoStop));
        foreach(FrameworkElement item in liveVideo.Children)item.HorizontalAlignment=HorizontalAlignment.Center;
        return Stack(false,range,tiles,heading,sources,pointerSwitch,prefs,recordScreen,videoTip,screenBack);
    }
    private void RefreshScreen(bool complete)
    {
        ShowLocations();
        bool live=session is VideoSession;
        tabs.Visibility=VisibleIf(!complete&&session==null);
        tabs.IsEnabled=!busy;
        bool show=!complete&&!live;
        ready.Visibility=VisibleIf(show&&!videoTab);
        screenPage.Visibility=VisibleIf(show&&videoTab);
        screenPage.IsEnabled=!busy;
        liveVideo.Visibility=VisibleIf(live);
        if(session is VideoSession video)
        {
            videoPause.Content=Caption(video.Paused?"\uE768":"\uE769",video.Paused?"继续":"暂停",false);
            videoStatus.Text=busy?"正在保存…":video.Paused?"已暂停":"正在录屏";
            liveDescription.Text=video.Resolution+"  ·  "+sources;
            videoPause.IsEnabled=videoStop.IsEnabled=!busy;
        }
        for(int i=0;i<2;i++)
        {
            bool selected=videoTab==(i==1);
            var label=T(i==1?"录屏":"录音",15,selected?"Ink":"Muted",selected);label.Margin=Gap(0,8);
            var title=Stack(true,Symbol(i==1?"\uE714":"\uE720",17,selected?"Accent":"Muted"),label);
            var line=new Border{Height=3,Width=24,CornerRadius=new(2),Margin=Gap(6),Opacity=selected?1:0};
            Paint(line,Border.BackgroundProperty,"Accent");
            tabButtons[i].Content=Stack(false,title,line);
        }
        string[] captions={"选区域","录整屏","录窗口"};
        for(int i=0;i<3;i++)
        {
            bool selected=(int)Video.Kind==i;
            var glyph=RecorderIcons.Icon(RecorderIcons.Range((CaptureKind)i),25,selected?"Accent":"Muted");
            var label=T(captions[i],14,selected?"Accent":"Ink",selected);
            label.Margin=Gap(8);
            var center=Stack(false,glyph,label);
            center.HorizontalAlignment=HorizontalAlignment.Center;
            var grid=new Grid();grid.Children.Add(center);
            if(selected){
                var badge=Symbol("\uE73E",15,"Accent");
                badge.HorizontalAlignment=HorizontalAlignment.Right;badge.VerticalAlignment=VerticalAlignment.Top;
                badge.Margin=new(0,8,8,0);grid.Children.Add(badge);
            }
            modes[i].Content=grid;
            Paint(modes[i],Control.BorderBrushProperty,selected?"Accent":"Line");
            modes[i].Background=selected?ColorOf(dark?"#243A4B":"#F4F9FF"):C("Card");
        }
        videoMic.IsChecked=Video.Mic;videoPc.IsChecked=Video.Desktop;
        screenAudioHint.Text=!Video.Mic&&!Video.Desktop?"静音录屏":Video.Kind==CaptureKind.Window&&Video.Desktop?"电脑声音包含其他应用的声音":"可多选";
        var knob=new Ellipse{Width=10,Height=10,HorizontalAlignment=Video.Cursor?HorizontalAlignment.Right:HorizontalAlignment.Left};
        Paint(knob,ShapeFill,Video.Cursor?"On":"Muted");
        var track=new Border{Child=knob,CornerRadius=new(10),Width=39,Height=20,Padding=new(4,0,4,0),BorderThickness=new(1)};
        Paint(track,Border.BackgroundProperty,Video.Cursor?"Accent":"Card");Paint(track,Border.BorderBrushProperty,Video.Cursor?"Accent":"Muted");
        pointerSwitch.Content=Row((25,RecorderIcons.Icon(RecorderIcons.Pointer,17)),(0,T("录制鼠标指针",13)),(-1,track));
        pointerSwitch.ToolTip=Video.Cursor?"已开启":"已关闭";
        Keys(keyChips,GlobalKey.Text(Video.Key,Video.Mods));
        bool conflict=Video.Key!=0&&screenKey!=null&&!screenKey.Enabled;
        if(conflict){var warning=T("已被占用",12,"Red");warning.Margin=Gap(0,7);keyChips.Children.Add(warning);}
        qualityValue.Text=$"{Video.Height}p · {Video.Fps} 帧/秒";videoHours.Text=Retention(settings.Hours);
        screenBack.Visibility=VisibleIf(showSettings);videoTip.Visibility=VisibleIf(!showSettings);
        screenBack.Content=T(clip?.IsVideo==true?"返回上次录屏":"返回上次录音",13,"Link");
        returnToClip.Content=T(clip?.IsVideo==true?"返回上次录屏":"返回上次录音",13,"Link");
        recordScreen.IsEnabled=!busy;
        if(complete)RefreshResult();
    }
    private void EditQuality()
    {
        int limit=Video.Height,fps=Video.Fps;
        var panel=Stack(false);
        Button? focus=null;
        void Group(string title,int[] values,string unit,Func<int> get,Action<int> set)
        {
            var text=T(title,14,"Ink",true);text.Margin=Gap(6,0,9);
            panel.Children.Add(text);
            var row=Stack(true);row.Margin=Gap(0,0,13);
            void PaintGroup(){
                foreach(Button b in row.Children)
                {
                    bool active=get()==(int)b.Tag;
                    Paint(b,Control.BackgroundProperty,active?"Accent":"Button");
                    Paint(b,Control.ForegroundProperty,active?"On":"Ink");
                }
            }
            foreach(int value in values){
                var b=ButtonOf(value+unit,value+unit,()=>{set(value);PaintGroup();});
                b.Tag=value;b.Width=128;b.Height=34;b.Margin=Gap(0,0,0,9);row.Children.Add(b);
                focus??=b;
            }
            PaintGroup();panel.Children.Add(row);
        }
        Group("最高分辨率",new[]{720,1080},"p",()=>limit,v=>limit=v);
        Group("帧率",new[]{30,60}," 帧/秒",()=>fps,v=>fps=v);
        OpenDialog("视频画质","保留选区原始比例，较小的画面不放大。",panel,()=>{
            Video.Height=limit;Video.Fps=fps;Save();CloseDialog();Refresh();
        },focus!,false);
    }
}
