using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace QingLuYin;
internal sealed class Graph:FrameworkElement
{
    private readonly float[] levels=new float[87];
    private float volume;
    private double current;
    private bool idle;
    public bool Idle { get=>idle;set{idle=value;InvalidateVisual();} }
    private static double Peak(double x,double center,double width) => Math.Exp(-Math.Pow((x-center)/width,2));
    public bool Meter { get;init; }
    public bool Preview { get;init; }
    public bool Dark {get;set;}
    public double Progress {get=>current;set{current=value;InvalidateVisual();}}
    public void Clear(){Array.Clear(levels);volume=0;current=0;InvalidateVisual();}
    public void Load(List<float> data)
    {
        Clear();
        for(int i=0;i<levels.Length;i++){
            int index=i*data.Count/levels.Length;
            int end=Math.Min(data.Count,Math.Max(index+1,(i+1)*data.Count/levels.Length));
            for(int j=index;j<end;j++)levels[i]=Math.Max(levels[i],data[j]);
        }
        InvalidateVisual();
    }
    public void Push(float value)
    {
        volume=Math.Max(value,volume*.8f);
        Array.Copy(levels,1,levels,0,levels.Length-1);
        levels[^1]=value;InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w=ActualWidth,h=ActualHeight;
        if(w<2 || h<2)return;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
        if(Meter)
        {
            var active=(Brush)FindResource("Accent");var idle=(Brush)FindResource("Track");
            for(int k=0;k<12;k++)dc.DrawRoundedRectangle(k<Math.Sqrt(volume)*12?active:idle,null,new(k*w/12,(h-14)/2,4,14),1.5,1.5);
            return;
        }
        var a=Dark?Color.FromRgb(107,211,255):Color.FromRgb(0,103,224);
        var b=Dark?Color.FromRgb(41,124,184):Color.FromRgb(117,203,255);
        var gradient=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,StartPoint=new(0,0),EndPoint=new(w,0),
            GradientStops={new(b,0),new(a,.46),new(a,.58),new(b,1)}};
        var subdued=(Brush)FindResource("Track");
        for(int i=0;i<levels.Length;i++)
        {
            double x=i/(double)(levels.Length-1);
            double height=Math.Min(h,3+Math.Sqrt(levels[i])*h*1.18);
            if(idle){
                // Decorative still waveform. No endpoint is opened in the ready state.
                double envelope=.31*Peak(x,.24,.074)+Peak(x,.47,.088)+.45*Peak(x,.64,.05)+.22*Peak(x,.755,.052);
                height=3+30*envelope*(.7+.26*Math.Sin(i*2.4)+.13*Math.Cos(i*1.49));
            }
            dc.DrawRoundedRectangle(Preview && current>0 && x>current ?subdued:gradient,null,
                new(x*(w-3),(h-height)/2,Math.Min(3,w/levels.Length*.68),height),1.5,1.5);
        }
    }
}
