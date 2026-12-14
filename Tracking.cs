using System;
using System.Drawing;

namespace HP2ShiftLight
{
    // eView::GetScreenPosition, RenderCars, CreateCarLightFlares and RenderChopper
    // supply these matrices and points in both stock and modified HP2 runtimes.
    internal sealed class Tracking
    {
        private readonly Action<int,byte[]> read;
        private readonly Func<int,int> word;
        private readonly byte[] screen=new byte[64], screenCheck=new byte[64], nodeData=new byte[60];
        // The normal pose starts at the position, with its orientation 64 bytes later.
        // The alternate pose puts its orientation first and its position at byte 64.
        private readonly byte[] pose=new byte[128];
        private readonly byte[] positionCheck=new byte[12];
        private readonly byte[] lastScreen=new byte[64],lastPosition=new byte[12];
        private int sampledCar,sampledCamera;
        private long viewChangedAt;
        private int positionAt,rotationAt;
        private readonly byte[] targetData=new byte[16], aircraft=new byte[12];
        private int model, carId;
        private long lastLookup=-1000;
        private Point3 left,right;
        private bool hasRight;
        private struct Point3 { public double X,Y,Z; }
        private static Point3 Vector(byte[] a,int at) {
            return new Point3 { X=F(a,at),Y=F(a,at+4),Z=F(a,at+8) };
        }
        private static float F(byte[] a,int at) { return BitConverter.ToSingle(a,at); }
        private static bool Valid(int a) { return Telemetry.IsGuestPointer(a); }
        internal Tracking(Action<int,byte[]> read,Func<int,int> word) { this.read=read; this.word=word; }
        internal void Reset() { carId=model=sampledCar=0; lastLookup=-1000; }
        private bool FindLights(int car,int info,long now)
        {
            if (model==info && carId==car) return true;
            if (now-lastLookup<250 && carId==car) return false;
            lastLookup=now; model=0; carId=car;
            int head=info+0x368, node=word(head), ls=0,rs=0;
            for(int i=0;i<64 && node!=head && Valid(node);i++) {
                read(node,nodeData);
                uint key=BitConverter.ToUInt32(nodeData,8);
                Point3 pt=Vector(nodeData,48);
                // The outboard stop lamps, or the paired rear running lamps on other models.
                int priority=key==0x7efcf06f || key==0x5f09c5e2 ? 2 :
                    key==0xbea9aee6 || key==0x944e5339 ? 1 : 0;
                if (priority>0 && Math.Abs(pt.Y)>.08 && Math.Abs(pt.X)<12 && Math.Abs(pt.Z)<6) {
                    if(pt.Y>0 && priority>ls) { left=pt; ls=priority; }
                    if(pt.Y<0 && priority>rs) { right=pt; rs=priority; }
                }
                node=BitConverter.ToInt32(nodeData,0);
            }
            if(ls==0 || node!=head) return false;
            hasRight=rs>0;
            // A single left marker still provides a lateral axis for the rear-view check.
            if(!hasRight) {right=left;right.Y=-left.Y;}
            model=info;
            return true;
        }
        private Point3 World(Point3 point)
        {
            Point3 p=Vector(pose,positionAt);
            p.X+=point.X*F(pose,rotationAt)+point.Y*F(pose,rotationAt+16)+point.Z*F(pose,rotationAt+32);
            p.Y+=point.X*F(pose,rotationAt+4)+point.Y*F(pose,rotationAt+20)+point.Z*F(pose,rotationAt+36);
            p.Z+=point.X*F(pose,rotationAt+8)+point.Y*F(pose,rotationAt+24)+point.Z*F(pose,rotationAt+40);
            return p;
        }
        private double Row(Point3 p,int at) {
            return p.X*F(screen,at)+p.Y*F(screen,16+at)+p.Z*F(screen,32+at)+F(screen,48+at);
        }
        private bool Project(Point3 pt,out PointF image)
        {
            image=PointF.Empty;
            double w=Row(pt,12);
            if (!(w>.0001)) return false;
            int ox=BitConverter.ToInt32(targetData,0),oy=BitConverter.ToInt32(targetData,4);
            int width=BitConverter.ToInt32(targetData,8),height=BitConverter.ToInt32(targetData,12);
            double x=Row(pt,0)/w-2048+width*.5, y=Row(pt,4)/w-2048+height*.5;
            if (!(x>=0 && y>=0 && x<width && y<height && y+oy<444 && x+ox<512)) return false;
            image=new PointF((float)((x+ox)/512),(float)((y+oy)/444)); return true;
        }
        public void Apply(ref Reading row,long now)
        {
            row.LeftVisible=row.RightVisible=row.LampTransient=row.Air.OnScreen=false;
            const int view=0x2c9630;
            int camera=word(view+56), target=word(view+48), projection=word(view+76);
            if (!Valid(camera) || !Valid(target) || !Valid(projection)) {row.LampTransient=true; return;}
            read(projection,screen); read(target+20,targetData);
            // The widescreen matrix builder temporarily publishes an expanded render-target width.
            int width=BitConverter.ToInt32(targetData,8);
            if(width<=0 || width>512) {row.LampTransient=true;return;}
            if (row.Air.Committed && Valid(row.Air.Heli)) {
                read(row.Air.Heli+0x380,aircraft);
                row.Air.OnScreen=Project(Vector(aircraft,0),out row.Air.Screen);
            }
            int car=row.Car;
            if (word(camera+0x1bc)==car || (word(car+0x514)&2)==0 || (word(car+0x4a8)&255)==0) return;
            int info=word(car+0x4b0);
            if(!Valid(info) || word(info)!=car || !FindLights(car,info,now)) {row.LampTransient=true;return;}
            bool alternate=(word(car+0x510)&2)!=0;
            int poseAddress=car+(alternate?0x4c0:0x50);
            rotationAt=alternate?0:64;
            positionAt=alternate?64:0;
            read(poseAddress,pose);
            read(projection,screenCheck);
            read(poseAddress+positionAt,positionCheck);
            if(!EqualBytes(screen,0,screenCheck) || !EqualBytes(pose,positionAt,positionCheck) ||
               word(view+76)!=projection || word(view+56)!=camera) {
                row.Air.OnScreen=false;row.LampTransient=true;return;
            }
            bool sameView=sampledCar==car && sampledCamera==camera && EqualBytes(screen,0,lastScreen);
            if(sameView && row.SpeedKmh>10 && now-viewChangedAt<35 && !EqualBytes(pose,positionAt,lastPosition)) {
                // Physics moved the car, but the chase view still has the previous
                // transform. Keep the previous complete pair until the view catches up.
                row.LampTransient=true; return;
            }
            if(!sameView) {
                sampledCar=car;sampledCamera=camera;viewChangedAt=now;
                Array.Copy(screen,lastScreen,screen.Length);
            }
            Array.Copy(pose,positionAt,lastPosition,0,12);
            bool l=Project(World(left),out row.LeftLamp), r=Project(World(right),out row.RightLamp);
            // Reversed screen order means the camera looks back at the front of the car.
            if(l && r && row.LeftLamp.X>=row.RightLamp.X) return;
            row.LeftVisible=l; row.RightVisible=hasRight && r;
        }
        private static bool EqualBytes(byte[] a,int offset,byte[] b) {
            for(int i=0;i<b.Length;i++) if(a[offset+i]!=b[i]) return false;
            return true;
        }
    }
}
