using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal sealed class FinishImage : Image {
    readonly LinearGradientBrush sheen;
    readonly TranslateTransform sweep;
    internal FinishImage(Card card=null){
        if(card==null||(card.Finish!="Foil"&&card.Finish!="Etched foil"))return;
        byte strength=(byte)(card.Finish=="Etched foil"?34:55);
        sweep=new TranslateTransform();
        sheen=new LinearGradientBrush{StartPoint=new Point(0,.22),EndPoint=new Point(1,.78),RelativeTransform=sweep};
        sheen.GradientStops.Add(new GradientStop(Colors.Transparent,.14));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(strength,102,224,238),.33));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(strength,220,165,250),.46));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(strength,255,231,157),.57));
        sheen.GradientStops.Add(new GradientStop(Colors.Transparent,.76));
        Loaded+=delegate{UpdateMotion();};
        Unloaded+=delegate{sweep.BeginAnimation(TranslateTransform.XProperty,null);};
        IsVisibleChanged+=delegate{UpdateMotion();};
    }
    void UpdateMotion(){
        if(!IsLoaded||!IsVisible||!SystemParameters.ClientAreaAnimation){
            sweep.BeginAnimation(TranslateTransform.XProperty,null);return;
        }
        var motion=new DoubleAnimation(-1.25,1.25,TimeSpan.FromSeconds(5.5)){
            RepeatBehavior=RepeatBehavior.Forever,
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
        };
        sweep.BeginAnimation(TranslateTransform.XProperty,motion);
    }
    protected override void OnRender(DrawingContext context){
        if(Source==null||RenderSize.Width<=0||RenderSize.Height<=0)return;
        var bounds=new Rect(RenderSize);
        double radius=Math.Min(bounds.Width,bounds.Height)*.045;
        context.PushClip(new RectangleGeometry(bounds,radius,radius));
        base.OnRender(context);
        if(sheen!=null)context.DrawRectangle(sheen,null,bounds);
        context.Pop();
    }
}
