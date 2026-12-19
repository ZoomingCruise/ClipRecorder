using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingLuYin;

internal static class RecorderIcons
{
    public const string Folder="M2,7 L2,5 Q2,4 3,4 H9 L11.5,6.5 H21 Q22,6.5 22,7.5 V19 Q22,20 21,20 H3 Q2,20 2,19 Z M2,9 H22";
    public const string Pointer="M5,2 L20,14 L13.5,14 L17,21 L13.5,22.5 L10,15.5 L5,20 Z";
    public static string Range(CaptureKind mode)=>mode switch
    {
        CaptureKind.Region=>"M2,8 V4 H6 M10,4 H14 M18,4 H22 V8 M22,11 V13 M22,16 V20 H18 M14,20 H10 M6,20 H2 V16 M2,13 V11",
        CaptureKind.Display=>"M3,3 H21 Q22,3 22,4 V16 Q22,17 21,17 H3 Q2,17 2,16 V4 Q2,3 3,3 Z M12,17 V21 M8,21 H16",
        _=>"M4,3 H20 Q22,3 22,5 V18 Q22,20 20,20 H4 Q2,20 2,18 V5 Q2,3 4,3 Z M2,8 H22 M5,5.5 H5.4 M8,5.5 H8.4"
    };

    public static Viewbox Icon(string data,double size,string key="Ink",Brush? ink=null)
    {
        var line=new Path{Data=Geometry.Parse(data),StrokeThickness=size<20?1.7:1.5,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        if(ink==null)line.SetResourceReference(Shape.StrokeProperty,key);else line.Stroke=ink;
        return new Viewbox{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            Child=new Canvas{Width=24,Height=24,Children={line}}};
    }
}
