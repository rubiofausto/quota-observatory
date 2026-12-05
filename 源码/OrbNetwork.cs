using System;
using System.Collections.Generic;
using System.Drawing;

sealed class OrbNetwork
{
    struct Node {
        internal double X,Y,Z;
        internal bool Bright;
    }
    struct ProjectedNode {
        internal float X,Y;
        internal double Opacity;
    }
    struct Link {
        internal int From,To;
        internal Link(int from,int to) { From=from; To=to; }
    }

    const int NodeCount=108;
    const double Tilt=-.29;
    readonly Node[] nodes=new Node[NodeCount];
    readonly ProjectedNode[] projected=new ProjectedNode[NodeCount];
    readonly List<Link> links=new List<Link>();

    internal OrbNetwork() {
        for(var i=0;i<nodes.Length;i++) {
            var y=1-(i+.5)*2/nodes.Length;
            var radius=Math.Sqrt(1-y*y);
            var angle=i*2.39996322973;
            nodes[i]=new Node{X=radius*Math.Cos(angle),Y=y,Z=radius*Math.Sin(angle),
                Bright=i%9==0 || i%13==0};
        }
        for(var i=0;i<nodes.Length;i++)for(var j=i+1;j<nodes.Length;j++) {
            var a=nodes[i];
            var b=nodes[j];
            var x=a.X-b.X;
            var y=a.Y-b.Y;
            var z=a.Z-b.Z;
            if(x*x+y*y+z*z<.43*.43)links.Add(new Link(i,j));
        }
    }

    internal void Draw(Graphics graphics,double rotation,Color upper,Color lower) {
        var sin=Math.Sin(rotation);
        var cos=Math.Cos(rotation);
        var tiltSin=Math.Sin(Tilt);
        var tiltCos=Math.Cos(Tilt);
        for(var i=0;i<nodes.Length;i++) {
            var node=nodes[i];
            var x=node.X*cos+node.Z*sin;
            var depth=node.Z*cos-node.X*sin;
            var localX=x*tiltCos-node.Y*tiltSin;
            var localY=x*tiltSin+node.Y*tiltCos;
            var radius=29.5+Math.Max(0,depth)*1.9;
            var awayFromText=Math.Min(1,Math.Max(0,(Math.Sqrt(localX*localX+localY*localY)-.43)/.46));
            var opacity=Math.Min(1,Math.Max(0,depth*3.1))*(.14+.86*awayFromText);
            projected[i]=new ProjectedNode{X=36+(float)(localX*radius),Y=36-(float)(localY*radius),Opacity=opacity};
        }

        using(var pen=new Pen(Color.Transparent,.53f))
        using(var brush=new SolidBrush(Color.Transparent)) {
            foreach(var link in links) {
                var a=projected[link.From];
                var b=projected[link.To];
                var opacity=Math.Min(a.Opacity,b.Opacity);
                if(opacity<=.025)continue;
                var bright=nodes[link.From].Bright || nodes[link.To].Bright;
                pen.Color=Color.FromArgb((int)((bright?151:92)*opacity),a.Y+b.Y<72?upper:lower);
                graphics.DrawLine(pen,a.X,a.Y,b.X,b.Y);
            }
            for(var i=0;i<nodes.Length;i++) {
                var point=projected[i];
                if(point.Opacity<=.025)continue;
                var color=point.Y<36?upper:lower;
                if(nodes[i].Bright) {
                    brush.Color=Color.FromArgb((int)(60*point.Opacity),color);
                    graphics.FillEllipse(brush,point.X-1.5f,point.Y-1.5f,3,3);
                    brush.Color=Color.FromArgb((int)(220*point.Opacity),Color.FromArgb(
                        (color.R+255)/2,(color.G+255)/2,(color.B+255)/2));
                    graphics.FillEllipse(brush,point.X-.58f,point.Y-.58f,1.16f,1.16f);
                } else {
                    brush.Color=Color.FromArgb((int)(145*point.Opacity),color);
                    graphics.FillEllipse(brush,point.X-.4f,point.Y-.4f,.8f,.8f);
                }
            }
        }
    }
}
