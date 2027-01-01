param([string]$Out)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;using System.IO;
public static class D{
 static Graphics g; static Bitmap b;
 static Color C(int r,int gg,int bb,int a=255){return Color.FromArgb(a,r,gg,bb);}
 static Color Sh(Color c,float f){return Color.FromArgb(c.A,Cl(c.R*f),Cl(c.G*f),Cl(c.B*f));}
 static int Cl(float v){return (int)Math.Max(0,Math.Min(255,v));}
 static void Begin(int w,int h){b=new Bitmap(w,h,PixelFormat.Format32bppArgb);g=Graphics.FromImage(b);g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.Transparent);}
 static void End(string p){g.Dispose();Directory.CreateDirectory(Path.GetDirectoryName(p));b.Save(p,ImageFormat.Png);b.Dispose();}
 static void Box(float x,float y,float w,float h,Color c,float pen=3){using(var br=new LinearGradientBrush(new RectangleF(x,y,w,h+1),Sh(c,1.08f),Sh(c,.86f),90f))g.FillRectangle(br,x,y,w,h);if(pen>0)using(var p=new Pen(C(28,30,34),pen))g.DrawRectangle(p,x,y,w,h);}
 static void Fill(float x,float y,float w,float h,Color c){using(var br=new SolidBrush(c))g.FillRectangle(br,x,y,w,h);}
 static void Line(float x1,float y1,float x2,float y2,Color c,float w=2){using(var p=new Pen(c,w)){p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;g.DrawLine(p,x1,y1,x2,y2);}}
 static void Dot(float x,float y,float r,Color c){using(var br=new SolidBrush(c))g.FillEllipse(br,x-r,y-r,r*2,r*2);}
 static void Poly(Color c,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var br=new SolidBrush(c))g.FillPolygon(br,p);using(var q=new Pen(C(28,30,34),2))g.DrawPolygon(q,p);}
 static void Stripes(float x,float y,float w,float h){var s=g.Save();g.SetClip(new RectangleF(x,y,w,h));Fill(x,y,w,h,C(240,196,40));for(float i=x-h;i<x+w+h;i+=16)using(var br=new SolidBrush(C(35,35,35)))g.FillPolygon(br,new[]{new PointF(i,y+h),new PointF(i+8,y+h),new PointF(i+8+h,y),new PointF(i+h,y)});g.Restore(s);using(var p=new Pen(C(28,30,34),2))g.DrawRectangle(p,x,y,w,h);}
 static void Sym(string k,float x,float y,float s){ // s = 尺寸
  Color d=C(45,49,56);float u=s/40f;
  switch(k){
   case "Fridge":for(int i=0;i<3;i++){double a=Math.PI*i/3;float dx=(float)Math.Cos(a)*16*u,dy=(float)Math.Sin(a)*16*u;Line(x-dx,y-dy,x+dx,y+dy,C(60,130,190),4*u);}break;
   case "Armory":Fill(x-18*u,y-6*u,30*u,7*u,d);Fill(x+10*u,y-5*u,10*u,3*u,d);Poly(d,x-18*u,y-2*u,x-8*u,y-2*u,x-13*u,y+13*u,x-20*u,y+13*u);Fill(x-2*u,y,6*u,11*u,d);break;
   case "Wardrobe":Poly(C(90,110,160),x-8*u,y-15*u,x+8*u,y-15*u,x+20*u,y-6*u,x+14*u,y+2*u,x+9*u,y-2*u,x+9*u,y+16*u,x-9*u,y+16*u,x-9*u,y-2*u,x-14*u,y+2*u,x-20*u,y-6*u);break;
   case "Armor":Poly(C(150,120,60),x,y-18*u,x+16*u,y-11*u,x+14*u,y+6*u,x,y+18*u,x-14*u,y+6*u,x-16*u,y-11*u);Line(x,y-14*u,x,y+13*u,d,2*u);break;
   case "Misc":Box(x-17*u,y-2*u,16*u,16*u,C(176,132,84),2*u);Box(x+1*u,y-2*u,16*u,16*u,C(176,132,84),2*u);Box(x-8*u,y-18*u,16*u,16*u,C(190,146,96),2*u);break;
   case "General":Box(x-16*u,y-12*u,32*u,25*u,C(178,140,92),2*u);Line(x-16*u,y-3*u,x+16*u,y-3*u,d,2*u);Fill(x-4*u,y-6*u,8*u,7*u,C(220,210,180));break;
  }}
 static void Handle(float x,float y){Fill(x-2,y-9,5,18,C(60,64,70));}
 static void Cabinet(string dir,string name,string kind,Color c,int cells){
  string p=dir+"/Buildings/"+name+"/"+name;int W=128*cells;
  foreach(string rot in new[]{"north","south"}){Begin(W,128);
   Box(6,8,W-12,34,Sh(c,1.06f));Fill(12,13,W-24,4,C(255,255,255,90));
   Box(6,42,W-12,80,c);
   if(rot=="north"){for(int i=0;i<cells;i++){Box(18+128*i,54,92,56,Sh(c,.9f),2);Line(26+128*i,70,102+128*i,70,Sh(c,.65f));Line(26+128*i,82,102+128*i,82,Sh(c,.65f));Line(26+128*i,94,102+128*i,94,Sh(c,.65f));}}
   else if(kind=="Loading"){Stripes(12,46,W-24,12);Box(20,64,W-40,50,C(70,74,80),2);for(int i=0;i<4;i++)Line(24,72+i*11,W-24,72+i*11,C(110,115,122));Poly(C(240,196,40),W/2f-12,82,W/2f+12,82,W/2f,100);}
   else{for(int i=0;i<cells;i++){float o=128*i;Box(12+o,48,51,68,Sh(c,1.02f),2);Box(65+o,48,51,68,Sh(c,1.02f),2);Handle(57+o,90);Handle(70+o,90);Fill(38+o,54,52,34,C(236,236,230));using(var q=new Pen(C(28,30,34),2))g.DrawRectangle(q,38+o,54,52,34);Sym(kind,64+o,71,30);}}
   End(p+"_"+rot+".png");}
  int H=128*cells;Begin(128,H);
  Box(24,8,80,H-80,Sh(c,1.06f));Fill(30,13,68,4,C(255,255,255,90));Box(24,H-72,80,66,c);
  if(kind=="Loading")Stripes(92,14,10,H-92);else for(int i=0;i<cells;i++)Fill(95,20+i*60,6,26,C(60,64,70));
  Line(34,H-54,86,H-54,Sh(c,.7f));Line(34,H-42,86,H-42,Sh(c,.7f));Line(34,H-30,86,H-30,Sh(c,.7f));
  End(p+"_east.png");}
 static void Controller(string dir){Color c=C(92,100,112);string p=dir+"/Buildings/Controller/Controller";
  foreach(string rot in new[]{"north","south"}){Begin(128,128);Box(14,8,100,30,Sh(c,1.2f));Fill(40,16,48,12,C(50,54,60));Box(14,38,100,84,c);
   if(rot=="south"){Box(22,46,84,28,C(24,40,52),2);Line(28,66,44,56,C(90,220,200),3);Line(44,56,60,64,C(90,220,200),3);Line(60,64,78,52,C(90,220,200),3);Line(78,52,98,58,C(90,220,200),3);for(int r=0;r<3;r++){Box(22,80+r*13,84,10,Sh(c,.75f),1.5f);Dot(30,85+r*13,2.6f,C(90,230,110));Dot(38,85+r*13,2.6f,r==1?C(240,190,60):C(90,230,110));Line(56,85+r*13,100,85+r*13,C(40,44,50));}}
   else{for(int r=0;r<5;r++)Line(28,52+r*9,100,52+r*9,C(45,49,56),3);Line(44,100,44,120,C(200,90,60),4);Line(54,100,54,120,C(70,130,200),4);Line(64,100,64,120,C(220,190,70),4);}
   End(p+"_"+rot+".png");}
  Begin(128,128);Box(22,8,84,48,Sh(c,1.2f));Fill(42,20,40,22,C(50,54,60));Box(22,56,84,66,c);Fill(98,60,6,56,C(90,220,200));for(int r=0;r<4;r++)Line(32,70+r*12,86,70+r*12,C(45,49,56),3);End(p+"_east.png");}
 static void Terminal(string dir,string name,bool on){string p=dir+"/Buildings/Terminal/"+name;Color c=C(110,118,130),s=on?C(30,70,88):C(26,28,32);
  // _south：掛在北面牆上，面板在上緣
  Begin(128,128);Box(22,2,84,40,c);Box(29,8,70,27,s,2);if(on){Line(35,15,70,15,C(120,235,220),3);Line(35,22,88,22,C(90,200,190),3);Line(35,29,60,29,C(90,200,190),3);Dot(101,38,2,C(90,230,110));}Fill(26,42,76,5,C(0,0,0,70));End(p+"_south.png");
  // _north：掛在南面牆上，只看得到背面
  Begin(128,128);Box(22,108,84,18,Sh(c,.85f));Fill(40,112,48,4,C(50,54,60));if(on)Fill(30,104,68,3,C(120,235,220,150));End(p+"_north.png");
  // _east：掛在西面牆上，面板在左緣
  Begin(128,128);Box(2,24,18,74,c);Fill(20,30,5,60,on?C(90,220,205):C(40,42,46));Fill(2,98,20,5,C(0,0,0,70));End(p+"_east.png");}
 static void Giz(string dir,string n,Action a){Begin(64,64);a();End(dir+"/UI/Gizmos/"+n+".png");}
 static void Chain(bool cut){using(var p=new Pen(C(225,228,232),6)){g.DrawEllipse(p,8,24,24,16);g.DrawEllipse(p,32,24,24,16);}if(!cut)Line(24,32,40,32,C(225,228,232),5);else Line(18,52,46,12,C(225,80,70),5);}
 static void Panel(){Box(8,10,48,34,C(130,138,150),2);Box(12,14,40,26,C(30,70,88),2);Fill(26,46,12,5,C(130,138,150));Fill(18,51,28,5,C(130,138,150));}
 public static void Run(string dir){
  Color steel=C(200,204,210);
  Cabinet(dir,"GeneralCabinet","General",steel,1);Cabinet(dir,"GeneralCabinetLarge","General",steel,2);Cabinet(dir,"FridgeCabinet","Fridge",C(205,226,242),1);
  Cabinet(dir,"ArmoryCabinet","Armory",C(176,184,180),1);Cabinet(dir,"WardrobeCabinet","Wardrobe",C(214,200,184),1);Cabinet(dir,"ArmorCabinet","Armor",C(188,184,204),1);
  Cabinet(dir,"MiscCabinet","Misc",C(206,204,190),1);Cabinet(dir,"LoadingCabinet","Loading",C(196,200,204),1);
  Controller(dir);Terminal(dir,"Terminal",true);
  Giz(dir,"Gizmo_OpenContents",()=>{Box(8,8,48,48,C(196,200,206),2);Line(8,24,56,24,C(60,64,70));Line(8,40,56,40,C(60,64,70));Fill(14,14,9,9,C(178,140,92));Fill(26,12,11,11,C(120,150,190));Fill(16,30,12,9,C(120,170,120));Fill(36,29,10,10,C(200,120,100));Fill(24,46,14,9,C(178,140,92));});
  Giz(dir,"Gizmo_OpenNetwork",()=>{Panel();Dot(22,30,3,C(120,235,220));Dot(42,30,3,C(120,235,220));Dot(32,20,3,C(120,235,220));Line(22,30,32,20,C(120,235,220));Line(42,30,32,20,C(120,235,220));});
  Giz(dir,"Gizmo_Link",()=>Chain(false));
  Giz(dir,"Gizmo_Organize",()=>{Color a=C(178,140,92);Box(6,12,16,12,a,2);Box(6,28,16,12,a,2);Box(6,44,16,12,a,2);Line(27,34,37,34,C(235,235,235),4);Poly(C(235,235,235),36,27,43,34,36,41);Box(46,12,13,44,a,2);Line(46,27,59,27,C(28,30,34));Line(46,41,59,41,C(28,30,34));});
  Giz(dir,"Gizmo_TerminalToggle",()=>{Panel();Dot(32,21,4,C(235,235,235));Fill(26,27,12,11,C(235,235,235));});
 }}
'@
[D]::Run($Out)
