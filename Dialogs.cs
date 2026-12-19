using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace QingLuYin;
internal partial class RecorderWindow
{
    private bool modal,keyMode,editingScreenKey;
    private int editCode,editMods;
    private Border? keyboardField;
    private StackPanel draft=Stack(true);
    private TextBlock message=T("",13,"Red");
    private Button submit=null!;
    private Window? notice;
    private TextBlock? noticeText;
    private readonly DispatcherTimer noticeTimer=new(){Interval=TimeSpan.FromSeconds(4)};
    private void CreateNotice()
    {
        if(notice!=null)return;
        noticeText=T("",14);noticeText.TextWrapping=TextWrapping.Wrap;noticeText.MaxWidth=370;
        noticeText.Foreground=Brushes.White;
        var border=new Border{Child=noticeText,CornerRadius=new(8),Padding=new(18,13,18,13),Background=ColorOf("#F0202937")};
        notice=new Window{ShowInTaskbar=false,ShowActivated=false,Topmost=true,WindowStyle=WindowStyle.None,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
            Background=Brushes.Transparent,Content=border,FontFamily=FontFamily,Cursor=Cursors.Hand,Title="轻录音状态"};
        notice.MouseLeftButtonDown+=(_,_)=>{notice.Hide();RestoreWindow();};
        notice.Closing+=(_,e)=>{if(!closed){e.Cancel=true;notice.Hide();}};
        noticeTimer.Tick+=(_,_)=>{noticeTimer.Stop();notice.Hide();};
    }
    private void PlaceNotice()
    {
        ((FrameworkElement)notice!.Content).Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var size=((FrameworkElement)notice.Content).DesiredSize;
        var area=SystemParameters.WorkArea;
        notice.Left=area.Right-size.Width-20;notice.Top=area.Bottom-size.Height-22;
        if(!notice.IsVisible)notice.Show();
    }
    private void Inform(string text,bool warn=false)
    {
        if(closed)return;
        CreateNotice();noticeTimer.Stop();
        noticeText!.Text=(warn?"⚠  ":"")+"轻录音   "+text;
        PlaceNotice();noticeTimer.Start();
    }
    private Button Link(string title,Action action)
    {
        var btn=ButtonOf(title,T(title,13,"Link"),action,quiet:true);
        btn.Padding=new(6,0,6,0);btn.Height=30;return btn;
    }
    private void OpenDialog(string title,string explain,UIElement contents,Action save,UIElement focus,bool key)
    {
        modal=true;keyMode=key;normal.IsEnabled=false;PauseMovie();
        if(output?.PlaybackState==NAudio.Wave.PlaybackState.Playing)Play();
        var details=T(explain);details.TextWrapping=TextWrapping.Wrap;details.LineHeight=22;details.Margin=Gap(12,0,18);
        message=T("",13,"Red");message.TextWrapping=TextWrapping.Wrap;message.Visibility=Visibility.Collapsed;message.Margin=Gap(6);
        var body=Stack(false,T(title,20,"Ink",true),details,contents,message);body.Margin=new(24,23,24,15);
        submit=ButtonOf(key?"保存":"确定",key?"保存":"确定",save,true);submit.Margin=Gap(0,0,0,4);submit.IsDefault=true;
        var cancel=ButtonOf("取消","取消",CloseDialog);cancel.Margin=Gap(0,4);
        submit.Height=cancel.Height=32;
        var actions=Row((0,submit),(0,cancel));actions.Margin=new(24,20,24,22);
        var bottom=new Border{Child=actions,CornerRadius=new(0,0,8,8)};Paint(bottom,Border.BackgroundProperty,"Bottom");
        var panel=Card(Stack(false,body,Rule(),bottom),"Panel",8);panel.Width=392;panel.VerticalAlignment=VerticalAlignment.Center;
        panel.Effect=new DropShadowEffect{BlurRadius=30,Opacity=.22,ShadowDepth=10,Direction=270};
        overlay.Children.Clear();overlay.Children.Add(panel);overlay.Visibility=Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(overlay,KeyboardNavigationMode.Cycle);
        focus.Focus();
    }
    private void CloseDialog()
    {
        modal=false;keyMode=false;keyboardField=null;normal.IsEnabled=true;
        overlay.Children.Clear();overlay.Visibility=Visibility.Collapsed;
        Focus();
    }
    private void Error(string? msg)
    {
        message.Text=msg??"";message.Visibility=VisibleIf(!string.IsNullOrEmpty(msg));submit.IsEnabled=string.IsNullOrEmpty(msg);
    }
    private void SetCandidate(int vk,int mods)
    {
        editCode=vk;editMods=mods;
        bool conflict=vk!=0 && (editingScreenKey?settings.Key==vk && settings.Mods==mods:Video.Key==vk && Video.Mods==mods);
        Keys(draft,GlobalKey.Text(vk,mods));
        Error(conflict?"此快捷键已用于"+(editingScreenKey?"录音":"录屏")+"，请换一个。":GlobalKey.Check(vk,mods));
        keyboardField?.Focus();
    }
    private void EditKey()=>EditShortcut(false);
    private void EditScreenKey()=>EditShortcut(true);
    private void EditShortcut(bool screen)
    {
        editingScreenKey=screen;
        draft=Stack(true);draft.HorizontalAlignment=HorizontalAlignment.Center;
        keyboardField=Card(draft,"Button",4);keyboardField.Focusable=true;keyboardField.Cursor=Cursors.IBeam;
        keyboardField.MouseLeftButtonDown+=(_,_)=>keyboardField?.Focus();
        keyboardField.Height=62;keyboardField.BorderThickness=new(1,1,1,2);keyboardField.BorderBrush=C("Accent");
        var label=T("请按下想用的单键或组合键",13,"Muted");label.Margin=Gap(0,0,6);
        var actions=Row((-1,Link(screen?"恢复默认值（F9）":"恢复默认值（F8）",()=>SetCandidate(screen?120:119,0))),(0,new Border()),(-1,Link("停用快捷键",()=>SetCandidate(0,0))));
        actions.Margin=new(-6,10,-6,0);
        OpenDialog(screen?"录屏快捷键":"录音快捷键",screen?"按一下选择录屏范围，录制中再按一下停止并复制。":"在其他应用中也能用。按一下开始，再按一下停止。",Stack(false,label,keyboardField,actions),()=>{
            if(!(screen?screenKey:global)!.Assign(editCode,editMods)){Error("快捷键已被占用，请换一个按键。");keyboardField?.Focus();return;}
            if(screen){Video.Key=editCode;Video.Mods=editMods;}
            else{settings.Key=editCode;settings.Mods=editMods;}
            Save();CloseDialog();Refresh();
        },keyboardField,true);
        SetCandidate(screen?Video.Key:settings.Key,screen?Video.Mods:settings.Mods);
    }
    private void KeyDownInWindow(object sender,KeyEventArgs e)
    {
        if(!modal)return;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key==Key.Escape){e.Handled=true;CloseDialog();return;}
        if(!keyMode||keyboardField?.IsKeyboardFocusWithin!=true || key is Key.Enter or Key.Tab)return;
        e.Handled=true;
        if(e.IsRepeat || key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)return;
        int vk=KeyInterop.VirtualKeyFromKey(key);
        if(vk==0){Error("请使用其他按键。");return;}
        SetCandidate(vk,(int)Keyboard.Modifiers);
        if(submit.IsEnabled && editMods==0 && vk is >=48 and <=57 or >=65 and <=90 or 32 or >=33 and <=40)
        {message.Text="单键会影响其他应用中的正常输入，建议加上 Ctrl 或 Alt。";message.Visibility=Visibility.Visible;}
    }
    private void EditTime(bool single)
    {
        var old=clip;
        int value=single?old!.Hours:settings.Hours;
        TextBox d=new TextBox{Text=(value/24).ToString(),MaxLength=2}, h=new TextBox{Text=(value%24).ToString(),MaxLength=2};
        int Read()
        {
            int n=0;string? err=null;
            if(!int.TryParse(d.Text,out int days)||days<0||days>99)err="请输入 0 到 99 之间的整数天数。";
            else if(!int.TryParse(h.Text,out int hours)||hours<0||hours>23)err="请输入 0 到 23 之间的整数小时数。";
            else if((n=days*24+hours)<1)err="文件至少需要保留 1 小时。";
            else if(single && old!.End.AddHours(n)<=DateTimeOffset.Now)err="此时间已过，请延长保留时间。";
            Error(err);return err==null?n:0;
        }
        Grid Number(TextBox box,int max,string unit)
        {
            void Change(int delta){
                int.TryParse(box.Text,out int x);box.Text=Math.Clamp(x+delta,0,max).ToString();
            }
            Button B(string glyph,int n)
            {
                var b=ButtonOf((n>0?"增加":"减少")+unit,Symbol(glyph,11),()=>Change(n),quiet:true);
                b.Height=30;return b;
            }
            var shell=Card(Row((0,box),(30,B("\uE70D",-1)),(30,B("\uE70E",1))),"Button",4);
            shell.Height=34;box.Height=31;
            box.GotKeyboardFocus+=(_,_)=>{shell.BorderBrush=C("Accent");box.SelectAll();};
            box.LostKeyboardFocus+=(_,_)=>shell.BorderBrush=C("Line");
            box.PreviewKeyDown+=(_,args)=>{if(args.Key is Key.Up or Key.Down){Change(args.Key==Key.Up?1:-1);args.Handled=true;}};
            box.TextChanged+=(_,_)=>Read();var text=T(unit);text.Margin=Gap(0,9);
            return Row((112,shell),(0,text));
        }
        var nums=Row((184,Number(d,99,"天")),(0,Number(h,23,"小时")));
        var reset=Link("恢复默认值（1 小时）",()=>{d.Text="0";h.Text="1";});reset.HorizontalAlignment=HorizontalAlignment.Left;reset.Margin=Gap(13,-6);
        OpenDialog(single?"更改本次文件的保留时间":"文件保留时间",
            single?"仅修改本次文件的保留时间，从录制结束时开始计算。":"录音和录屏共用此设置。到期仅删除临时文件，已粘贴的副本不受影响。",Stack(false,nums,reset),()=>{
                var hours=Read();if(hours==0)return;
                if(single){try{clip=old!.ChangeHours(hours);ExpiryText();}catch(Exception e){Error(e.Message);return;}}
                else {settings.Hours=hours;Save();Refresh();}
                CloseDialog();
            },d,false);
    }
}
