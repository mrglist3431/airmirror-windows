namespace AirMirror.Control;
static class VideoCoordinates
{
    // GStreamer preserves the picture's aspect ratio, adding black margins.
    public static (double X,double Y)? Map(double width,double height,double aspect,double x,double y)
    {
        if(width<=0||height<=0||!double.IsFinite(width+height+x+y+aspect))return null;
        double w=width,h=height;
        if(aspect>0){w=Math.Min(width,height*aspect);h=Math.Min(height,width/aspect);}
        double left=(width-w)/2,top=(height-h)/2;
        if(x<left||x>left+w||y<top||y>top+h)return null;
        return(Math.Clamp((x-left)/w,0,1),Math.Clamp((y-top)/h,0,1));
    }
}
