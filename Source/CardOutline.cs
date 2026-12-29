using System;
using System.Collections.Generic;
using System.Windows;

// Find connected edges on a reduced frame, then check the four sides for
// sufficient contrast. Corners stay in image coordinates as the preview scales.
internal static class CardOutline {
    static double Length(Point a,Point b){return (a-b).Length;}
    internal static List<Point[]> Candidates(byte[] bgra,int width,int height){
        int step=Math.Max(1,Math.Max(width,height)/360),w=width/step,h=height/step;
        var gray=new int[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int p=4*(y*step*width+x*step);
            gray[y*w+x]=(bgra[p]+2*bgra[p+1]+bgra[p+2])/4;
        }
        var strong=TraceEdges(gray,w,h,step,42);
        return strong.Count>0?strong:TraceEdges(gray,w,h,step,20);
    }
    static List<Point[]> TraceEdges(int[] gray,int w,int h,int step,int threshold){
        var edges=new bool[w*h];var visited=new bool[w*h];
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++){
            int i=y*w+x;
            edges[i]=Math.Abs(gray[i-1]-gray[i+1])+Math.Abs(gray[i-w]-gray[i+w])>threshold;
        }
        var found=new List<Point[]>();
        var queue=new Queue<int>();
        for(int seed=0;seed<edges.Length;seed++){
            if(!edges[seed]||visited[seed])continue;
            visited[seed]=true;queue.Enqueue(seed);
            var corners=new Point[4];var extrema=new double[]{double.MinValue,double.MinValue,double.MinValue,double.MinValue};
            while(queue.Count>0){
                int i=queue.Dequeue(),x=i%w,y=i/w;
                for(int k=0;k<4;k++){
                    int v=k==0?-x-y:k==1?x-y:k==2?x+y:y-x;
                    if(v>extrema[k]){extrema[k]=v;corners[k]=new Point(x,y);}
                }
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
                    int n=i+dy*w+dx;
                    if(edges[n]&&!visited[n]){visited[n]=true;queue.Enqueue(n);}
                }
            }
            double a=Length(corners[0],corners[1]),b=Length(corners[1],corners[2]);
            double ratio=Math.Min(a,b)/Math.Max(1,Math.Max(a,b));
            if(a*b<w*h*.035||ratio<.53||ratio>.88)continue;
            if(Math.Abs(Length(corners[2],corners[3])-a)>a*.25||Math.Abs(Length(corners[3],corners[0])-b)>b*.25)continue;
            if(Math.Abs(Vector.Multiply(corners[1]-corners[0],corners[2]-corners[1]))>a*b*.32)continue;
            bool supported=true;
            for(int k=0;k<4;k++){
                int hits=0;
                for(int t=1;t<=20;t++){
                    var p=corners[k]+(corners[(k+1)%4]-corners[k])*(t/21.0);
                    int i=(int)Math.Round(p.Y)*w+(int)Math.Round(p.X);
                    for(int dy=-1;dy<=1;dy++)if(edges[i+dy*w-1]||edges[i+dy*w]||edges[i+dy*w+1]){hits++;break;}
                }
                if(hits<14){supported=false;break;}
            }
            if(supported){for(int k=0;k<4;k++)corners[k]=new Point(corners[k].X*step,corners[k].Y*step);found.Add(corners);}
        }
        return found;
    }
}
