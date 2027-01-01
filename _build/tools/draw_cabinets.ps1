param([string]$Out,[string]$Cur)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;using System.IO;
public static class F{
 static Graphics g; static Color K=Color.FromArgb(28,30,34);
 static Color C(int r,int gg,int b,int a=255){return Color.FromArgb(a,r,gg,b);}
 static int Cl(float v){return (int)Math.Max(0,Math.Min(255,v));}
 static Color Sh(Color c,float f){return Color.FromArgb(c.A,Cl(c.R*f),Cl(c.G*f),Cl(c.B*f));}
 static void Box(float x,float y,float w,float h,Color c,float pen=3){using(var br=new LinearGradientBrush(new RectangleF(x,y-1,w,h+2),Sh(c,1.1f),Sh(c,.85f),90f))g.FillRectangle(br,x,y,w,h);if(pen>0)using(var p=new Pen(K,pen))g.DrawRectangle(p,x,y,w,h);}
 static void Fill(float x,float y,float w,float h,Color c){using(var br=new SolidBrush(c))g.FillRectangle(br,x,y,w,h);}
 static void Line(float a,float b,float c2,float d,Color c,float w=3){using(var p=new Pen(c,w)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,a,b,c2,d);}}
 static void Dot(float x,float y,float r,Color c){using(var br=new SolidBrush(c))g.FillEllipse(br,x-r,y-r,2*r,2*r);}
 static void Poly(Color c,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var br=new SolidBrush(c))g.FillPolygon(br,p);using(var q=new Pen(K,2))g.DrawPolygon(q,p);}
 static void Snow(float x,float y,float s,Color c){for(int i=0;i<3;i++){double a=Math.PI*i/3+Math.PI/6;float dx=(float)Math.Cos(a)*s,dy=(float)Math.Sin(a)*s;Line(x-dx,y-dy,x+dx,y+dy,c,s/4);}}
 static void Shirt(float x,float y,float u,Color c){Poly(c,x-8*u,y-15*u,x+8*u,y-15*u,x+20*u,y-6*u,x+14*u,y+2*u,x+9*u,y-2*u,x+9*u,y+16*u,x-9*u,y+16*u,x-9*u,y-2*u,x-14*u,y+2*u,x-20*u,y-6*u);}
 static void Shield(float x,float y,float u,Color c){Poly(c,x,y-18*u,x+16*u,y-11*u,x+14*u,y+6*u,x,y+18*u,x-14*u,y+6*u,x-16*u,y-11*u);}
 static void Gun(float x,float y,float u,Color c){Fill(x-18*u,y-6*u,30*u,7*u,c);Fill(x+10*u,y-5*u,10*u,3*u,c);Fill(x-18*u,y,7*u,13*u,c);Fill(x-2*u,y,6*u,10*u,c);}
 static void Crate(float x,float y,float s,Color c){Box(x,y,s,s,c,2);Line(x+3,y+3,x+s-3,y+s-3,Sh(c,.7f),2);Line(x+s-3,y+3,x+3,y+s-3,Sh(c,.7f),2);}
 // 0 一般 1 軍械 2 衣物 3 鎧甲 4 雜物 5 冰箱
 static Color[] Col={C(196,164,112),C(112,128,92),C(110,134,186),C(146,112,176),C(196,120,72),C(196,228,244)};
 static void Sym(int k,float x,float y,float u){Color w=C(245,245,240);switch(k){case 0:Crate(x-14*u,y-14*u,28*u,C(214,180,124));break;case 1:Gun(x,y,u,w);break;case 2:Shirt(x,y,u,w);break;case 3:Shield(x,y,u,w);break;case 4:Crate(x-18*u,y-2*u,17*u,C(235,190,140));Crate(x+1*u,y-2*u,17*u,C(235,190,140));Crate(x-8*u,y-20*u,17*u,C(235,190,140));break;case 5:Snow(x,y,17*u,C(50,120,190));break;}}
 static void A(int k){Color c=Col[k];Box(6,8,116,34,Sh(c,1.12f));Fill(12,13,104,4,C(255,255,255,110));Box(6,42,116,80,c);Box(14,50,100,64,Sh(c,.86f),2);Sym(k,64,82,1.35f);}
 static void B(int k){Color c=Col[k];switch(k){
  case 0:Box(6,8,116,34,Sh(c,1.12f));Box(6,42,116,80,c);for(int r=0;r<2;r++)for(int i=0;i<2;i++){Box(13+i*53,48+r*36,49,32,Sh(c,1.04f),2);Fill(30+i*53,60+r*36,15,5,C(70,60,45));}break;
  case 1:Box(6,8,116,34,Sh(c,1.12f));Box(6,42,116,80,c);Box(14,48,100,68,C(44,50,44),2);for(int i=0;i<4;i++){float x=26+i*25;Fill(x-2,54,4,34,C(190,196,200));Fill(x-5,80,10,14,C(150,104,60));Fill(x-4,94,8,14,C(120,80,46));}Fill(14,74,100,4,C(90,100,84));break;
  case 2:Box(6,8,116,34,Sh(c,1.12f));Box(6,42,116,80,c);Box(14,48,100,68,C(48,54,76),2);Line(16,56,112,56,C(210,214,220),3);Color[] s={C(200,84,74),C(236,232,220),C(90,160,120),C(222,178,70)};for(int i=0;i<4;i++){Fill(20+i*23,60,18,42,s[i]);using(var p=new Pen(K,2))g.DrawRectangle(p,20+i*23,60,18,42);}break;
  case 3:Box(6,8,116,34,Sh(c,1.12f));Box(6,42,116,80,c);Box(18,47,92,70,C(34,34,52),2);Fill(22,50,4,64,C(150,230,255));Fill(102,50,4,64,C(150,230,255));Shield(64,82,1.55f,C(214,208,226));Fill(56,74,16,5,C(90,200,240));break;
  case 4:Fill(6,20,6,102,C(110,70,44));Fill(116,20,6,102,C(110,70,44));Box(6,44,116,7,c,2);Box(6,82,116,7,c,2);Box(6,115,116,7,c,2);Crate(16,14,30,C(206,160,104));Crate(54,20,24,C(150,160,170));Crate(84,12,32,C(206,160,104));Crate(18,55,27,C(150,160,170));Crate(56,53,29,C(206,160,104));Crate(90,59,23,C(170,130,90));Crate(16,90,25,C(206,160,104));Crate(60,90,25,C(150,160,170));Crate(88,90,25,C(206,160,104));break;
  case 5:Box(10,6,108,30,Sh(c,1.05f));Box(10,36,108,34,c);Box(10,70,108,52,c);Fill(20,44,5,18,C(80,96,110));Fill(20,78,5,30,C(80,96,110));Box(80,44,28,16,C(24,44,60),2);Fill(85,50,18,4,C(110,230,255));Snow(72,94,15,C(50,120,190));for(int i=0;i<4;i++)Line(34+i*20,116,46+i*20,116,C(110,130,146),3);break;}}

 static string dir;
 static void Save(string name,string rot,int w,int h,Action a){var b=new Bitmap(w,h,PixelFormat.Format32bppArgb);g=Graphics.FromImage(b);g.SmoothingMode=SmoothingMode.AntiAlias;a();g.Dispose();
  // B-3：鮮豔度 60%，亮度不變
  var o=new Bitmap(w,h,PixelFormat.Format32bppArgb);float sat=.6f,lr=.3f*(1-sat),lg=.59f*(1-sat),lb=.11f*(1-sat);var ia=new ImageAttributes();ia.SetColorMatrix(new ColorMatrix(new float[][]{new float[]{lr+sat,lr,lr,0,0},new float[]{lg,lg+sat,lg,0,0},new float[]{lb,lb,lb+sat,0,0},new float[]{0,0,0,1,0},new float[]{0,0,0,0,1}}));
  using(var q=Graphics.FromImage(o)){q.CompositingMode=CompositingMode.SourceCopy;q.DrawImage(b,new Rectangle(0,0,w,h),0,0,w,h,GraphicsUnit.Pixel,ia);}
  Directory.CreateDirectory(dir+"/"+name);o.Save(dir+"/"+name+"/"+name+"_"+rot+".png",ImageFormat.Png);}
 static void Back(int k,int cells){Color c=Col[k];int W=128*cells;
  if(k==4){B(4);for(int i=0;i<3;i++)Line(12,22+i*0,12,22,c);Line(12,24,116,112,C(110,70,44),4);Line(116,24,12,112,C(110,70,44),4);return;}
  if(k==5){Box(10,6,108,30,Sh(c,1.05f));Box(10,36,108,86,c);Box(24,50,80,34,Sh(c,.72f),2);for(int i=0;i<4;i++)Line(32,57+i*7,96,57+i*7,C(90,108,122),2.5f);Fill(30,96,30,14,C(70,84,96));Line(96,100,96,121,C(50,56,62),4);return;}
  Box(6,8,W-12,34,Sh(c,1.12f));Box(6,42,W-12,80,c);for(int i=0;i<cells;i++){Box(18+128*i,54,92,56,Sh(c,.9f),2);for(int j=0;j<3;j++)Line(28+128*i,68+j*14,100+128*i,68+j*14,Sh(c,.68f));}}
 static void Side(int k,int cells){Color c=Col[k];int H=128*cells;
  if(k==4){Color w=C(110,70,44);Crate(38,12,26,C(206,160,104));Crate(66,16,22,C(150,160,170));for(int i=0;i<3;i++){float y=i==0?44:i==1?82:115;if(i>0){Crate(38,y-27,26,i==1?C(150,160,170):C(206,160,104));Crate(68,y-25,24,i==1?C(206,160,104):C(170,130,90));}Box(28,y,72,7,c,2);}Fill(28,20,6,102,w);Fill(94,20,6,102,w);Line(31,24,97,112,w,3);return;}
  Box(24,8,80,H-80,Sh(c,1.12f));Box(24,H-72,80,66,c);Box(34,H-62,52,46,Sh(c,.9f),2);
  for(int i=0;i<cells;i++){float o=i*60;
   if(k==0){Fill(97,16+o,5,14,C(70,60,45));Fill(97,34+o,5,14,C(70,60,45));}
   if(k==1){for(int j=0;j<3;j++)Fill(94,16+j*11,9,5,C(150,104,60));}
   if(k==2){Color[] s={C(200,84,74),C(236,232,220),C(90,160,120)};for(int j=0;j<3;j++)Fill(94,14+j*12,9,9,s[j]);}
   if(k==3)Fill(97,14,5,36,C(150,230,255));
   if(k==5){Fill(97,18,5,24,C(80,96,110));}}
  if(k==0||k==2)for(int j=0;j<2;j++)Line(42,H-48+j*14,78,H-48+j*14,Sh(c,.68f));
  if(k==1)Gun(60,H-40,.95f,C(245,245,240));if(k==3)Shield(60,H-39,.95f,C(214,208,226));if(k==5)Snow(60,H-39,13,C(50,120,190));}
 static void Large(){Color c=Col[0];Box(6,8,244,34,Sh(c,1.12f));Box(6,42,244,80,c);for(int r=0;r<2;r++)for(int i=0;i<4;i++){Box(13+i*58,48+r*36,55,32,Sh(c,1.04f),2);Fill(33+i*58,60+r*36,15,5,C(70,60,45));}}
 static void Stripes(float x,float y,float w,float h){var s=g.Save();g.SetClip(new RectangleF(x,y,w,h));Fill(x,y,w,h,C(240,196,40));for(float i=x-h;i<x+w+h;i+=16)using(var br=new SolidBrush(K))g.FillPolygon(br,new[]{new PointF(i,y+h),new PointF(i+8,y+h),new PointF(i+8+h,y),new PointF(i+h,y)});g.Restore(s);using(var p=new Pen(K,2))g.DrawRectangle(p,x,y,w,h);}
 static void Loading(string rot){Color c=C(142,152,164);
  if(rot=="east"){Box(24,8,80,48,Sh(c,1.12f));Box(24,56,80,66,c);Stripes(92,12,10,40);for(int i=0;i<3;i++)Line(34,74+i*14,90,74+i*14,Sh(c,.68f));return;}
  Box(6,8,116,34,Sh(c,1.12f));Box(6,42,116,80,c);if(rot=="north"){Box(18,54,92,56,Sh(c,.9f),2);for(int j=0;j<3;j++)Line(28,68+j*14,100,68+j*14,Sh(c,.68f));return;}
  Stripes(12,46,104,12);Box(20,64,88,50,C(70,76,84),2);for(int i=0;i<4;i++)Line(26,73+i*11,102,73+i*11,C(110,117,126));Poly(C(240,196,40),52,82,76,82,64,102);}
 public static void Run(string o,string cur){dir=o;string[] n={"GeneralCabinet","ArmoryCabinet","WardrobeCabinet","ArmorCabinet","MiscCabinet","FridgeCabinet"};
  for(int i=0;i<6;i++){int k=i;Save(n[k],"south",128,128,()=>B(k));Save(n[k],"north",128,128,()=>Back(k,1));Save(n[k],"east",128,128,()=>Side(k,1));}
  Save("GeneralCabinetLarge","south",256,128,Large);Save("GeneralCabinetLarge","north",256,128,()=>Back(0,2));Save("GeneralCabinetLarge","east",128,256,()=>Side(0,2));
  foreach(string r in new[]{"south","north","east"}){string x=r;Save("LoadingCabinet",r,128,128,()=>Loading(x));}
  var s=new Bitmap(1290,460);var q=Graphics.FromImage(s);q.Clear(C(104,70,46));string[] all={"GeneralCabinet","ArmoryCabinet","WardrobeCabinet","ArmorCabinet","MiscCabinet","FridgeCabinet","LoadingCabinet","GeneralCabinetLarge"};string[] rs={"south","east","north"};
  for(int i=0;i<8;i++)for(int r=0;r<3;r++)using(var im=Image.FromFile(o+"/"+all[i]+"/"+all[i]+"_"+rs[r]+".png")){if(i==7&&r==1)q.DrawImage(im,1190,150,64,128);else q.DrawImage(im,8+i*138,8+r*150,i==7?256:128,128);}
  s.Save(o+"_sheet.png",ImageFormat.Png);}
}
'@
[F]::Run($Out,$Cur)
