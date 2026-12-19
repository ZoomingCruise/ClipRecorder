using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QingLuYin;

internal partial class RecorderWindow
{
    private readonly TextBlock pasteSuffix=T("  即可粘贴录音文件",14,"Muted"),resultInfo=T("",12,"Muted");
    private readonly MediaElement movie=new(){LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Manual,
        ScrubbingEnabled=true,Stretch=Stretch.Uniform};
    private readonly Slider scrub=new(){Minimum=0,Maximum=1,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(12,0,12,6)};
    private TextBlock fileSymbol=null!;
    private Grid audioControls=null!,movieControls=null!;
    private Button movieButton=null!;
    private bool playingMovie,updatingMovie,failedMovie;
    private string? loadedPath;
    private Grid BuildMoviePlayer()
    {
        var container=new Grid{Height=183,Background=ColorOf("#152030"),ClipToBounds=true};
        movieButton=ButtonOf("预览视频",Symbol("\uE768",21,"On"),ToggleMovie,true);
        movieButton.Background=ColorOf("#CD142034");movieButton.BorderThickness=new(0);
        movieButton.Height=movieButton.Width=46;movieButton.Clip=new EllipseGeometry(new Point(23,23),23,23);
        container.Children.Add(movie);container.Children.Add(movieButton);container.Children.Add(scrub);
        movie.MouseLeftButtonDown+=(_,_)=>ToggleMovie();
        container.MouseEnter+=(_,_)=>movieButton.Opacity=1;
        container.MouseLeave+=(_,_)=>movieButton.Opacity=playingMovie?0:1;
        movie.MediaOpened+=(_,_)=>{if(!playingMovie)movie.Pause();};
        movie.MediaEnded+=(_,_)=>{PauseMovie();movie.Position=TimeSpan.Zero;};
        movie.MediaFailed+=(_,e)=>{
            if(loadedPath==null)return;
            Program.Log(e.ErrorException);failedMovie=true;playingMovie=false;
            movieButton.Opacity=1;movieButton.Content=Symbol("\uE8A7",19,"On");
            movieButton.ToolTip="使用系统播放器打开";
        };
        scrub.ValueChanged+=(_,_)=>{
            if(!updatingMovie&&movie.NaturalDuration.HasTimeSpan)
                movie.Position=movie.NaturalDuration.TimeSpan*scrub.Value;
        };
        resultInfo.HorizontalAlignment=HorizontalAlignment.Center;resultInfo.Margin=Gap(12);
        return container;
    }
    private void RefreshResult()
    {
        bool video=clip?.IsVideo==true;
        pasteSuffix.Text=video?"  即可粘贴视频文件":"  即可粘贴录音文件";
        fileSymbol.Text=video?"\uE714":"\uE8D6";
        audioControls.Visibility=VisibleIf(!video);movieControls.Visibility=VisibleIf(video);
        resultInfo.Visibility=VisibleIf(video);resultInfo.Text=clip?.Sources??"";
        fresh.Content=Caption("\uE710",video?"新录屏":"新录音",true);
        System.Windows.Automation.AutomationProperties.SetName(fresh,video?"新录屏":"新录音");
        if(video){againHint.Visibility=Visibility.Collapsed;LoadMovie();}
    }
    private void LoadMovie()
    {
        if(!IsVisible || showSettings || clip is not {IsVideo:true} current || loadedPath==current.Path)return;
        loadedPath=current.Path;failedMovie=false;
        movieButton.Content=Symbol("\uE768",21,"On");movieButton.ToolTip="播放";
        movie.Source=new Uri(loadedPath);movie.Pause();movie.Position=TimeSpan.Zero;
    }
    private void ToggleMovie()
    {
        if(clip is not {IsVideo:true} current)return;
        if(failedMovie)
        {
            try{Process.Start(new ProcessStartInfo(current.Path){UseShellExecute=true});}
            catch(Exception e){Program.Log(e);Inform("未找到可用的视频播放器。",true);}
            return;
        }
        if(playingMovie){PauseMovie();return;}
        LoadMovie();movie.Play();playingMovie=true;
        movieButton.Content=Symbol("\uE769",20,"On");movieButton.ToolTip="暂停";
    }
    private void PauseMovie()
    {
        if(!playingMovie)return;
        playingMovie=false;movie.Pause();movieButton.Content=Symbol("\uE768",21,"On");
        movieButton.Opacity=1;movieButton.ToolTip="播放";
    }
    private void ReleaseMovie()
    {
        if(loadedPath==null)return;
        PauseMovie();loadedPath=null;movie.Close();movie.Source=null;
    }
    private void TickMovie(Clip current)
    {
        var duration=movie.NaturalDuration.HasTimeSpan?movie.NaturalDuration.TimeSpan:current.Length;
        if(duration.TotalSeconds<=0)return;
        if(!scrub.IsMouseCaptureWithin){
            updatingMovie=true;
            scrub.Value=movie.Position.TotalSeconds/duration.TotalSeconds;
            updatingMovie=false;
        }
        meta.Text=Clock(movie.Position)+" / "+Clock(duration)+"  ·  "+movieMeta;
    }
    private string movieMeta="";
}
