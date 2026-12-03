using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;

[assembly: AssemblyTitle("JungleDesktop")]
[assembly: AssemblyProduct("JungleDesktop")]
[assembly: AssemblyDescription("USB display desktop streaming")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyInformationalVersion("1.0.1")]

namespace JungleDesktop {
 sealed class DeviceResponseTimeoutException : TimeoutException { public DeviceResponseTimeoutException(string message):base(message){} }
 sealed class NativeSerialTransportException : IOException {
  public readonly int Code; public readonly string Stage;
  public NativeSerialTransportException(string stage,int code):base(stage+": "+new Win32Exception(code).Message){Stage=stage;Code=code;}
  public bool IsDisconnect {get{return Code==2||Code==3||Code==6||Code==21||Code==22||Code==31||Code==55||Code==1167||Code==995;}}
 }
 sealed class NativeSerial : IDisposable {
  [StructLayout(LayoutKind.Sequential)]
  struct Dcb {
   public uint length, baud, flags;
   public ushort reserved, xonLimit, xoffLimit;
   public byte byteSize, parity, stopBits, xonChar, xoffChar, errorChar, eofChar, eventChar;
   public ushort reserved1;
  }
  [StructLayout(LayoutKind.Sequential)]
  struct Timeouts { public uint readInterval, readMultiplier, readConstant, writeMultiplier, writeConstant; }
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
  static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool GetCommState(SafeFileHandle h, ref Dcb dcb);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetCommState(SafeFileHandle h, ref Dcb dcb);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetCommTimeouts(SafeFileHandle h, ref Timeouts t);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool WriteFile(SafeFileHandle h, byte[] bytes, int count, out int written, IntPtr overlapped);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, byte[] bytes, int count, out int read, IntPtr overlapped);
  readonly string name;
  SafeFileHandle handle;
  readonly byte[] input = new byte[4096];
  int offset, available;
  public Func<bool> Cancelled = delegate { return false; };
  public NativeSerial(string port) { name=port; }
  public bool IsOpen { get { return handle!=null && !handle.IsInvalid && !handle.IsClosed; } }
  static IOException Failure(string stage) { return new NativeSerialTransportException(stage,Marshal.GetLastWin32Error()); }
  public void Open() {
   handle=CreateFile(@"\\.\"+name,0xc0000000,0,IntPtr.Zero,3,0,IntPtr.Zero);
   if(handle.IsInvalid) throw Failure("CreateFile " + name);
   Dcb d=new Dcb(); d.length=(uint)Marshal.SizeOf(typeof(Dcb));
   if(!GetCommState(handle,ref d)) throw Failure("GetCommState");
   if(d.baud!=2000000 || d.byteSize!=8 || d.parity!=0 || d.stopBits!=0) {
    d.baud=2000000; d.byteSize=8; d.parity=0; d.stopBits=0;
    if(!SetCommState(handle,ref d)) throw Failure("SetCommState");
   }
   Timeouts t=new Timeouts { readInterval=50, readMultiplier=0, readConstant=500, writeMultiplier=0, writeConstant=1500 };
   if(!SetCommTimeouts(handle,ref t)) throw Failure("SetCommTimeouts");
  }
  public void Write(byte[] data,int start,int count) {
   if(Cancelled()) throw new OperationCanceledException();
   byte[] buffer=data; if(start!=0||count!=data.Length) { buffer=new byte[count]; Array.Copy(data,start,buffer,0,count); }
   int written;
   if(!WriteFile(handle,buffer,count,out written,IntPtr.Zero)) throw Failure("WriteFile");
   if(written!=count) throw new IOException("WriteFile: partial write " + written + "/" + count);
  }
  public int ReadByte() {
   if(Cancelled()) throw new OperationCanceledException();
   if(offset>=available) {
    int read; if(!ReadFile(handle,input,input.Length,out read,IntPtr.Zero)) throw Failure("ReadFile");
    if(read==0) throw new DeviceResponseTimeoutException("ReadFile: device response timeout");
    offset=0; available=read;
   }
   return input[offset++];
  }
  public void Dispose() { if(handle!=null)handle.Dispose(); }
 }
 static class Protocol {
  public static byte[] Command(byte key) { byte[] b={0x55,0xaa,7,0,key,0,0}; int s=0; for(int i=0;i<5;i++)s+=b[i]; b[5]=(byte)s;b[6]=(byte)(s>>8);return b; }
  public static byte[] Envelope(byte[] jpeg) { byte[] b=new byte[jpeg.Length+6]; Array.Copy(BitConverter.GetBytes((uint)jpeg.Length),b,4);Array.Copy(jpeg,0,b,4,jpeg.Length);int s=0;for(int i=0;i<b.Length-2;i++)s+=b[i];b[b.Length-2]=(byte)s;b[b.Length-1]=(byte)(s>>8);return b; }
  public static byte[] ReadFrame(NativeSerial p) { int prev=-1; DateTime until=DateTime.UtcNow.AddSeconds(5); while(DateTime.UtcNow<until) { int v=p.ReadByte(); if(prev==0x55&&v==0xaa) { int lo=p.ReadByte(),hi=p.ReadByte();int n=lo|(hi<<8);if(n<7||n>16384)throw new IOException("Invalid response length");byte[] b=new byte[n];b[0]=0x55;b[1]=0xaa;b[2]=(byte)lo;b[3]=(byte)hi;for(int i=4;i<n;i++)b[i]=(byte)p.ReadByte();int sum=0;for(int i=0;i<n-2;i++)sum+=b[i];if((sum&65535)!=(b[n-2]|b[n-1]<<8))throw new IOException("Response checksum mismatch");if(b[4]!=6)throw new IOException("Unexpected response command");byte[] payload=new byte[n-7];Array.Copy(b,5,payload,0,payload.Length);return payload;}prev=v;} throw new DeviceResponseTimeoutException("Device response timeout"); }
  public static void ValidateInfo(string json) {
   var root = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
   if (root == null || (root.ContainsKey("status") && Convert.ToInt32(root["status"]) != 200))
    throw new IOException("Device status is not successful");
   var info = root;
   if (root.ContainsKey("data")) info = root["data"] as Dictionary<string,object>;
   if (info == null || !info.ContainsKey("model") || Convert.ToString(info["model"]) != "D215-NOR-FL7707N-9.16inch-hor" || !info.ContainsKey("width") || !info.ContainsKey("height"))
    throw new IOException("Device identity mismatch");
   int w = Convert.ToInt32(info["width"]), h = Convert.ToInt32(info["height"]);
   if (!((w == 462 && h == 1920) || (w == 1920 && h == 462))) throw new IOException("Device resolution mismatch");
   if (!info.ContainsKey("version") || Convert.ToString(info["version"]) != "3.2") throw new IOException("Unsupported firmware");
  }
  public static bool IdentityMatches(string expected,string actual){return expected!=null && actual!=null && String.Equals(expected,actual,StringComparison.Ordinal);}
  public static string DeviceUid(string json) {
   var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);var info=root.ContainsKey("data")?root["data"] as Dictionary<string,object>:root;
   if(info==null || !info.ContainsKey("uid") || !(info["uid"] is string) || String.IsNullOrWhiteSpace((string)info["uid"]))return null;
   return Convert.ToString(info["uid"]);
  }
  public static string Probe(NativeSerial p, Func<bool> cancelled) {
   p.Cancelled=cancelled; p.Open(); Thread.Sleep(200);
   if (cancelled()) throw new OperationCanceledException();
   p.Write(new byte[]{255,217,255,217,0,0,0,0},0,8); Thread.Sleep(200);
   if (cancelled()) throw new OperationCanceledException();
   byte[] q=Command(6); p.Write(q,0,q.Length);
   string json=Encoding.UTF8.GetString(ReadFrame(p));
   if (cancelled()) throw new OperationCanceledException();
   ValidateInfo(json); return json;
  }
  public static string Probe(NativeSerial p) { return Probe(p, delegate { return false; }); }
  public static NativeSerial Port(string name) { return new NativeSerial(name); }
  public static List<string> FindPorts() { var a=new List<string>();using(var s=new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'") ) foreach(ManagementObject m in s.Get()) {string id=Convert.ToString(m["PNPDeviceID"]).ToUpperInvariant();string name=Convert.ToString(m["Name"]);if(id.Contains("VID_33C3&PID_7792")&&name.Contains("(COM")){int i=name.LastIndexOf("(COM");int j=name.IndexOf(')',i);if(j>i)a.Add(name.Substring(i+1,j-i-1));}}return a; }
 }
 sealed class Capture : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct POINT {public int x,y;}
  [StructLayout(LayoutKind.Sequential)] struct CURSORINFO {public int cbSize,flags;public IntPtr hCursor;public POINT pt;}
  [StructLayout(LayoutKind.Sequential)] struct ICONINFO {public bool fIcon;public int xHotspot,yHotspot;public IntPtr hbmMask,hbmColor;}
  [DllImport("user32.dll")] static extern bool GetCursorInfo(out CURSORINFO c);
  [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h,out ICONINFO i);
  [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr h,int w,int ht,int step,IntPtr brush,int flags);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
  readonly Rectangle bounds;
  public readonly Bitmap source;
  readonly Graphics sourceGraphics;
  public double LastCaptureMs;
  public Capture(Rectangle r, int angle) {
   bounds=r;
   source=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb);
   sourceGraphics=Graphics.FromImage(source);
  }
  public Bitmap Grab() {
   long start=Stopwatch.GetTimestamp();
   sourceGraphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy);
   CURSORINFO c=new CURSORINFO(); c.cbSize=Marshal.SizeOf(c);
   if(GetCursorInfo(out c)&&c.flags==1&&bounds.Contains(c.pt.x,c.pt.y)) {
    ICONINFO i;
    if(GetIconInfo(c.hCursor,out i)) {
     IntPtr dc=sourceGraphics.GetHdc();
     try { DrawIconEx(dc,c.pt.x-bounds.X-i.xHotspot,c.pt.y-bounds.Y-i.yHotspot,c.hCursor,0,0,0,IntPtr.Zero,3); }
     finally { sourceGraphics.ReleaseHdc(dc); if(i.hbmColor!=IntPtr.Zero)DeleteObject(i.hbmColor); if(i.hbmMask!=IntPtr.Zero)DeleteObject(i.hbmMask); }
    }
   }
   long captured=Stopwatch.GetTimestamp();
   LastCaptureMs=(captured-start)*1000.0/Stopwatch.Frequency;
   return source;
  }
  public static void DrawRotated(Bitmap image, Graphics target, int angle) {
   target.ResetTransform();
   if(angle==270) { using(var matrix=new System.Drawing.Drawing2D.Matrix(0,-1,1,0,0,image.Width))target.Transform=matrix; }
   else { using(var matrix=new System.Drawing.Drawing2D.Matrix(0,1,-1,0,image.Height,0))target.Transform=matrix; }
   target.DrawImage(image,0,0,image.Width,image.Height);
  }
  public static void TestRotation() {
   foreach(int angle in new int[]{90,270}) using(Bitmap original=new Bitmap(4,3,PixelFormat.Format24bppRgb)) {
    for(int y=0;y<3;y++)for(int x=0;x<4;x++)original.SetPixel(x,y,Color.FromArgb(x*40,y*60,10));
    using(Bitmap expected=(Bitmap)original.Clone()) using(Bitmap actual=new Bitmap(3,4,PixelFormat.Format24bppRgb)) {
     expected.RotateFlip(angle==270?RotateFlipType.Rotate270FlipNone:RotateFlipType.Rotate90FlipNone);
     using(Graphics g=Graphics.FromImage(actual))DrawRotated(original,g,angle);
     for(int y=0;y<4;y++)for(int x=0;x<3;x++)if(expected.GetPixel(x,y)!=actual.GetPixel(x,y))throw new Exception("Rotation mismatch "+angle+" at "+x+","+y);
    }
   }
  }
  public void Dispose() { sourceGraphics.Dispose(); source.Dispose(); }
  static ImageCodecInfo FindCodec() { foreach(var c in ImageCodecInfo.GetImageEncoders())if(c.MimeType=="image/jpeg")return c; throw new IOException("JPEG encoder unavailable"); }
  static readonly ImageCodecInfo jpegCodec=FindCodec();
  public static void CheckJpeg(byte[] data) { int i=2; while(i+9<data.Length) { if(data[i++]!=255) throw new IOException("Invalid JPEG marker"); int marker=data[i++]; while(marker==255)marker=data[i++]; if(marker==0xd9||marker==0xda)break; int len=(data[i]<<8)|data[i+1]; if(len<2||i+len>data.Length)throw new IOException("Invalid JPEG segment"); if(marker==0xc0) { if(data[i+7]!=3||data[i+9]!=0x22||data[i+12]!=0x11||data[i+15]!=0x11)throw new IOException("JPEG is not baseline 4:2:0"); return; } i+=len; } throw new IOException("JPEG baseline frame missing"); }
  public static byte[] Jpeg(Bitmap b) { for(long q=85;q>=10;q-=5){using(var ep=new EncoderParameters(1)){ep.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,q);using(var ms=new MemoryStream()){b.Save(ms,jpegCodec,ep);if(ms.Length<=90*1024){byte[] data=ms.ToArray();CheckJpeg(data);return data;}}}}throw new IOException("JPEG exceeds 90 KiB even at minimum quality"); }
 }
 // Two capture surfaces and one rotated surface; a single pending frame.
 sealed class FramePipeline : IDisposable {
  readonly object gate=new object();
  readonly Capture[] slots;
  readonly int[] state=new int[2]; // 0 free, 1 producer, 2 pending, 3 consumer
  readonly Rectangle bounds;
  readonly string device;
  readonly int rate;
  readonly Func<bool> cancelled;
  readonly bool fake;
  readonly Thread producer;
  bool stopping; Exception failure;
  public long produced, dropped; public double captureTotalMs;
  public FramePipeline(Rectangle rect,string monitor,int fps,Func<bool> cancel) : this(rect,monitor,fps,cancel,false) { }
  FramePipeline(Rectangle rect,string monitor,int fps,Func<bool> cancel,bool test) {
   bounds=rect; device=monitor; rate=fps; cancelled=cancel; fake=test;
   slots=new Capture[] { new Capture(rect,0), new Capture(rect,0) };
   producer=new Thread(Produce); producer.IsBackground=false; producer.Start();
  }
  void Produce() {
   var clock=Stopwatch.StartNew(); long sequence=0;
   try {
    while(true) {
     int slot=-1;
     lock(gate) {
      if(stopping||cancelled())return;
      for(int i=0;i<2;i++)if(state[i]==0){slot=i;break;}
      if(slot<0)for(int i=0;i<2;i++)if(state[i]==2){slot=i;dropped++;break;}
      if(slot<0){Monitor.Wait(gate,25);continue;}
      state[slot]=1;
     }
     if(!fake) {
      bool exists=false; foreach(Screen screen in Screen.AllScreens)if(screen.DeviceName==device&&screen.Bounds==bounds)exists=true;
      if(!exists)throw new IOException("Selected monitor no longer present");
      slots[slot].Grab();
     }
     lock(gate) {
      produced++; captureTotalMs+=slots[slot].LastCaptureMs;
      for(int i=0;i<2;i++)if(state[i]==2){state[i]=0;dropped++;}
      state[slot]=2; Monitor.PulseAll(gate);
     }
     sequence++; double delay=sequence*1000.0/rate-clock.Elapsed.TotalMilliseconds;
     if(delay>0) { lock(gate) { while(!stopping&&!cancelled() && (delay=sequence*1000.0/rate-clock.Elapsed.TotalMilliseconds)>0)Monitor.Wait(gate,Math.Max(1,(int)delay)); } }
     else if(delay < -1000.0/rate) { sequence=(long)(clock.Elapsed.TotalMilliseconds*rate/1000.0); }
    }
   } catch(Exception e) { lock(gate) { failure=e; Monitor.PulseAll(gate); } }
  }
  public int Take() {
   lock(gate) {
    while(true) {
     if(failure!=null)throw new IOException("Capture producer: "+failure.Message,failure);
     if(stopping||cancelled())return -1;
     for(int i=0;i<2;i++)if(state[i]==2){state[i]=3;return i;}
     Monitor.Wait(gate,50);
    }
   }
  }
  public Bitmap Image(int slot) { return slots[slot].source; }
  public void Release(int slot) { lock(gate) { state[slot]=0; Monitor.PulseAll(gate); } }
  public void Metrics(StreamResult result) { lock(gate) { result.produced=produced; result.dropped=dropped; result.captureTotalMs=captureTotalMs; result.captureMs=produced>0?captureTotalMs/produced:0; } }
  public static void SelfTest() {
   var p=new FramePipeline(new Rectangle(0,0,2,2),"synthetic",120,delegate{return false;},true);
   try {
    Thread.Sleep(150); int slot=p.Take(); if(slot<0)throw new Exception("Pipeline failed to produce"); p.Release(slot);
    var result=new StreamResult(); p.Metrics(result);
    if(result.produced<2 || result.dropped<1)throw new Exception("Pipeline did not replace stale frames");
   } finally { p.Dispose(); }
   if(p.producer.IsAlive)throw new Exception("Pipeline producer did not stop");
  }
  public void Dispose() {
   lock(gate) { stopping=true; Monitor.PulseAll(gate); }
   producer.Join();
   foreach(Capture slot in slots)slot.Dispose();
  }
 }
 sealed class BlockJpegReader : IDisposable {
 const int Limit=2*1024*1024; readonly Stream source; readonly byte[] input=new byte[65536]; int pos,end; readonly MemoryStream output=new MemoryStream();
 public BlockJpegReader(Stream s){source=s;}
 void Fill(){if(pos==end){end=source.Read(input,0,input.Length);pos=0;if(end<=0)throw new EndOfStreamException("JPEG stream ended");}}
 void Add(int offset,int count){if(output.Length+count>Limit)throw new IOException("JPEG source frame exceeds 2 MiB");output.Write(input,offset,count);}
 int Next(){Fill();Add(pos,1);return input[pos++];}
 void Copy(int count){while(count>0){Fill();int n=Math.Min(count,end-pos);Add(pos,n);pos+=n;count-=n;}}
 void Scan(){while(true){Fill();int marker=Array.IndexOf(input,(byte)255,pos,end-pos);int n=marker<0?end-pos:marker-pos+1;Add(pos,n);pos+=n;if(marker>=0)return;}}
 public byte[] Read(){output.SetLength(0);output.Position=0;if(Next()!=255||Next()!=216)throw new IOException("JPEG SOI missing");bool scan=false;while(true){int marker;if(scan){Scan();do{marker=Next();}while(marker==255);if(marker==0||(marker>=0xd0&&marker<=0xd7))continue;if(marker==0xd9)return output.ToArray();scan=false;}else{if(Next()!=255)throw new IOException("JPEG marker missing");do{marker=Next();}while(marker==255);if(marker==0xd9)return output.ToArray();}if(marker==0xd8||marker==1||(marker>=0xd0&&marker<=0xd7))continue;int len=(Next()<<8)|Next();if(len<2)throw new IOException("Invalid JPEG segment");Copy(len-2);if(marker==0xda)scan=true;}}
 public void Dispose(){output.Dispose();}
}
 static class JpegStream {
  public static void Validate(byte[] frame) {
   Capture.CheckJpeg(frame);
   int i=2; while(i+9<frame.Length) {
    if(frame[i++]!=255)throw new IOException("Invalid JPEG header"); int marker=frame[i++];
    while(marker==255)marker=frame[i++];
    if(marker==0xc0) { int h=(frame[i+3]<<8)|frame[i+4], w=(frame[i+5]<<8)|frame[i+6];
     if(w!=462||h!=1920)throw new IOException("Unexpected JPEG size "+w+"x"+h); return; }
    if(marker==0xda || marker==0xd9)break;
    int n=(frame[i]<<8)|frame[i+1]; if(n<2||i+n>frame.Length)throw new IOException("Invalid JPEG segment"); i+=n;
   }
   throw new IOException("JPEG dimensions missing");
  }
  sealed class Fragmented : Stream {
   readonly Stream source; readonly int max;
   public Fragmented(byte[] bytes,int size){source=new MemoryStream(bytes);max=size;}
   public override int Read(byte[] b,int o,int c){return source.Read(b,o,Math.Min(c,max));}
   public override bool CanRead{get{return true;}} public override bool CanSeek{get{return false;}} public override bool CanWrite{get{return false;}}
   public override long Length{get{throw new NotSupportedException();}} public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
   public override void Flush(){} public override long Seek(long x,SeekOrigin y){throw new NotSupportedException();} public override void SetLength(long x){throw new NotSupportedException();} public override void Write(byte[] x,int y,int z){throw new NotSupportedException();}
   protected override void Dispose(bool disposing){if(disposing)source.Dispose();base.Dispose(disposing);}
  }
  static bool Equal(byte[] a,byte[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
  static void Reject(byte[] data) { bool rejected=false;using(var input=new Fragmented(data,3))using(var reader=new BlockJpegReader(input)){try{reader.Read();}catch(IOException){rejected=true;}}if(!rejected)throw new Exception("Invalid JPEG accepted"); }
  public static void SelfTest() {
   byte[] fixture={255,216,255,225,0,6,255,217,1,2,255,218,0,2,42,255,0,217,255,208,3,255,255,217};
   byte[] real;using(var bitmap=new Bitmap(462,1920))real=Capture.Jpeg(bitmap);
   byte[] concatenated=new byte[real.Length*2+fixture.Length];Buffer.BlockCopy(real,0,concatenated,0,real.Length);Buffer.BlockCopy(fixture,0,concatenated,real.Length,fixture.Length);Buffer.BlockCopy(real,0,concatenated,real.Length+fixture.Length,real.Length);
   foreach(int fragment in new int[]{1,2,3,7,64,4096})using(var input=new Fragmented(concatenated,fragment))using(var reader=new BlockJpegReader(input)){
    if(!Equal(reader.Read(),real)||!Equal(reader.Read(),fixture)||!Equal(reader.Read(),real))throw new Exception("JPEG fragmented concatenation: "+fragment);
   }
   Reject(new byte[]{255,216,255,225,0,1});Reject(new byte[]{255,216,255,218,0,2,1,255});
   byte[] exact=new byte[2*1024*1024];exact[0]=255;exact[1]=216;exact[2]=255;exact[3]=218;exact[4]=0;exact[5]=2;exact[exact.Length-2]=255;exact[exact.Length-1]=217;
   using(var input=new MemoryStream(exact))using(var reader=new BlockJpegReader(input)){if(!Equal(reader.Read(),exact))throw new Exception("JPEG exact size limit");}
   byte[] oversized=new byte[exact.Length+1];Buffer.BlockCopy(exact,0,oversized,0,exact.Length-2);oversized[oversized.Length-2]=255;oversized[oversized.Length-1]=217;Reject(oversized);
  }
 }
 sealed class WgcPipeline : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct POINT {public int x,y;}
  [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT point,uint flags);
  readonly object gate=new object(); readonly Func<bool> cancelled; readonly Process process;
  readonly Thread reader, errors; byte[] pending; long pendingArrival; bool stopping; Exception failure;
  readonly StringBuilder stderr=new StringBuilder();
  public long produced,dropped;
  public WgcPipeline(Rectangle bounds, int angle, int rate, int encoderThreads, Func<bool> cancel) {
   cancelled=cancel;
   string ffmpeg=FindFfmpeg();
   if(ffmpeg==null)throw new IOException("FFmpeg not found. Install FFmpeg or place ffmpeg.exe in the app's tools folder.");
   POINT center=new POINT { x=bounds.X+bounds.Width/2, y=bounds.Y+bounds.Height/2 };
   IntPtr handle=MonitorFromPoint(center,0); if(handle==IntPtr.Zero)throw new IOException("Monitor handle unavailable");
   var info=new ProcessStartInfo(ffmpeg, "-hide_banner -loglevel warning -nostats -filter_threads 2 -f lavfi -i gfxcapture=hmonitor="+handle.ToInt64()+":max_framerate="+rate+":display_border=0 -vf hwdownload,format=bgra,transpose="+(angle==270?2:1)+",format=yuvj420p -c:v mjpeg -threads "+encoderThreads+" -q:v 5 -enc_time_base:v filter -fps_mode passthrough -f image2pipe pipe:1");
   info.UseShellExecute=false; info.CreateNoWindow=true; info.RedirectStandardOutput=true; info.RedirectStandardError=true; info.RedirectStandardInput=false;
   process=Process.Start(info); if(process==null)throw new IOException("Failed to start WGC ffmpeg");
   errors=new Thread(ReadErrors); errors.IsBackground=false; errors.Start();
   reader=new Thread(ReadFrames); reader.IsBackground=false; reader.Start();
  }
  static string FindFfmpeg() {
   var paths=new List<string>();
   paths.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"tools\ffmpeg.exe"));
   paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WinGet\Links\ffmpeg.exe"));
   foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)) {
    try { if(!String.IsNullOrWhiteSpace(dir))paths.Add(Path.Combine(dir.Trim().Trim('"'),"ffmpeg.exe")); } catch(ArgumentException) { }
   }
   foreach(string path in paths)if(File.Exists(path))return path;
   return null;
  }
  void ReadErrors() { try { var c=new char[512]; int n; while((n=process.StandardError.Read(c,0,c.Length))>0)lock(gate) { stderr.Append(c,0,n); if(stderr.Length>4096)stderr.Remove(0,stderr.Length-4096); } } catch(Exception) {} }
  void ReadFrames() {
   try { using(var stream=process.StandardOutput.BaseStream) using(var jpegReader=new BlockJpegReader(stream)) while(true) {
    byte[] frame=jpegReader.Read(); long arrival=Stopwatch.GetTimestamp(); JpegStream.Validate(frame);
    lock(gate) { if(stopping)return; produced++; if(pending!=null)dropped++; pending=frame; pendingArrival=arrival; Monitor.PulseAll(gate); }
   } } catch(Exception e) { lock(gate) { if(!stopping)failure=e; Monitor.PulseAll(gate); } }
  }
  public byte[] Take(out long arrival) {
   arrival=0; lock(gate) { while(true) {
    if(failure!=null)throw new IOException("WGC source: "+failure.Message+"; ffmpeg: "+stderr.ToString(),failure);
    if(stopping||cancelled())return null;
    if(pending!=null){byte[] frame=pending;arrival=pendingArrival;pending=null;return frame;}
    Monitor.Wait(gate,200);
    if(pending==null && failure==null)return null;
   } }
  }
  public void Metrics(StreamResult result) { lock(gate) { result.produced=produced; result.dropped=dropped; result.sourceFps=produced/Math.Max(0.001,result.elapsedSeconds); } }
  public void Dispose() {
   lock(gate) { stopping=true; pending=null; Monitor.PulseAll(gate); }
   try { if(!process.HasExited) { process.CloseMainWindow(); if(!process.WaitForExit(300))process.Kill(); } } catch(InvalidOperationException) {}
   reader.Join(); errors.Join(); process.Dispose();
  }
 }
 sealed class SenderWait : IDisposable {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes,string name,uint flags,uint access);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr completion,IntPtr arg,bool resume);
  [DllImport("kernel32.dll", SetLastError=true)] static extern uint WaitForSingleObject(SafeWaitHandle handle,uint milliseconds);
  SafeWaitHandle handle; readonly StreamResult result; readonly long frequency;
  public SenderWait(string requested,StreamResult r,long ticksPerSecond) {
   result=r;frequency=ticksPerSecond;r.timerRequested=requested;r.timerMode="sleep";
   if(requested=="precise") {
    try { handle=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x001F0003);if(handle.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());r.timerMode="precise"; }
    catch(Exception e) { if(handle!=null){handle.Dispose();handle=null;}r.timerFallbackReason=e.Message; }
   }
  }
  public void Wait(long ticks) {
   if(handle!=null) {
    long due=-Math.Max(1L,(long)Math.Ceiling(ticks*10000000.0/frequency));
    if(SetWaitableTimer(handle,ref due,0,IntPtr.Zero,IntPtr.Zero,false)) {
     uint resultCode=WaitForSingleObject(handle,0xffffffff);
     if(resultCode==0)return;
     result.timerFallbackReason="WaitForSingleObject failed: "+new Win32Exception(Marshal.GetLastWin32Error()).Message;
    } else result.timerFallbackReason="SetWaitableTimer failed: "+new Win32Exception(Marshal.GetLastWin32Error()).Message;
    handle.Dispose();handle=null;result.timerMode="sleep";
   }
   Thread.Sleep((int)Math.Max(1,Math.Ceiling(ticks*1000.0/frequency)));
  }
  public void Dispose() { if(handle!=null)handle.Dispose(); }
 }
 // Pace from each actual write start; never accumulate missed send slots.
 sealed class SenderPacer {
  readonly long frequency, period; readonly Func<long> clock; readonly Action<long> sleep; long previous=-1;
  public SenderPacer(int fps, long ticksPerSecond, Func<long> now, Action<long> wait) { frequency=ticksPerSecond;period=(ticksPerSecond+fps-1)/fps;clock=now;sleep=wait; }
  public bool Wait(Func<bool> cancelled) {
   while(!cancelled()) {
    long remaining=previous<0 ? 0 : previous+period-clock();
    if(remaining<=0)return true;
    long slice=Math.Min(remaining,Math.Max(1,frequency/100));
    sleep(slice);
   }
   return false;
  }
  public void Sent(long actualWriteStart) { previous=actualWriteStart; }
  public static void SelfTest() {
   long now=1000;bool cancel=false;var p=new SenderPacer(50,1000,delegate{return now;},delegate(long ms){if(ms>10)throw new Exception("Pacer wait bound");now+=ms;});
   if(!p.Wait(delegate{return cancel;}))throw new Exception("Pacer first frame");p.Sent(now);
   if(!p.Wait(delegate{return cancel;})||now!=1020)throw new Exception("Pacer minimum spacing");p.Sent(now);
   now=1100;if(!p.Wait(delegate{return cancel;})||now!=1100)throw new Exception("Pacer late frame");p.Sent(now);
   if(!p.Wait(delegate{return cancel;})||now!=1120)throw new Exception("Pacer catch-up burst");p.Sent(now);
   now=5000;if(!p.Wait(delegate{return cancel;})||now!=5000)throw new Exception("Pacer idle gap");p.Sent(now);
   var c=new SenderPacer(1,1000,delegate{return now;},delegate(long ms){now+=ms;cancel=true;});c.Sent(now);
   if(c.Wait(delegate{return cancel;})||now!=5010)throw new Exception("Pacer cancellation");
   long fine=0;var precise=new SenderPacer(50,1000000,delegate{return fine;},delegate(long ticks){if(ticks>10000)throw new Exception("Precise wait bound");fine+=Math.Max(1,ticks/2);});precise.Sent(fine);
   if(!precise.Wait(delegate{return false;})||fine!=20000)throw new Exception("Precise deadline recheck");
  }
 }
 // Write-start timestamps are monotonic. The gap sample is bounded to the latest 4096 intervals.
 sealed class WriteMetrics {
  readonly long frequency; readonly Queue<long> recent=new Queue<long>(); readonly double[] gaps=new double[4096];
  int count, next; long previous=-1, ageCount; double ageSum, ageMax;
  public WriteMetrics(long ticksPerSecond) { frequency=ticksPerSecond; }
  public void Record(long writeStart, long arrival) {
   if(previous>=0) { gaps[next]=(writeStart-previous)*1000.0/frequency; next=(next+1)%gaps.Length; if(count<gaps.Length)count++; }
   previous=writeStart; recent.Enqueue(writeStart);
   if(arrival>0) { double age=(writeStart-arrival)*1000.0/frequency; ageCount++; ageSum+=age; ageMax=Math.Max(ageMax,age); }
  }
  public void Update(StreamResult r,long now) {
   while(recent.Count>0 && now-recent.Peek()>=2*frequency)recent.Dequeue();
   r.rollingUsbFps=recent.Count/2.0; r.writeGapSamples=count;
   if(count>0) { double[] sorted=new double[count]; Array.Copy(gaps,sorted,count); Array.Sort(sorted); double sum=0; foreach(double gap in sorted)sum+=gap; r.writeGapMinMs=sorted[0];r.writeGapAvgMs=sum/count;r.writeGapP95Ms=sorted[(int)Math.Ceiling(count*.95)-1];r.writeGapMaxMs=sorted[count-1]; }
   r.jpegArrivalAgeSamples=ageCount; if(ageCount>0){r.jpegArrivalToWriteAvgMs=ageSum/ageCount;r.jpegArrivalToWriteMaxMs=ageMax;}
  }
  public static void SelfTest() {
   var m=new WriteMetrics(1000);var r=new StreamResult();m.Record(1000,900);m.Record(1100,1050);m.Record(1300,0);m.Update(r,1300);
   if(r.rollingUsbFps!=1.5 || r.writeGapSamples!=2 || r.writeGapMinMs!=100 || r.writeGapAvgMs!=150 || r.writeGapP95Ms!=200 || r.writeGapMaxMs!=200 || r.jpegArrivalAgeSamples!=2 || r.jpegArrivalToWriteAvgMs!=75 || r.jpegArrivalToWriteMaxMs!=100)throw new Exception("Write metrics values");
   m.Update(r,3300);if(r.rollingUsbFps!=0)throw new Exception("Rolling FPS expiry");
   for(int i=0;i<4100;i++)m.Record(3400+i,0);m.Update(r,7500);if(r.writeGapSamples!=4096 || r.writeGapMaxMs!=1 || r.writeGapP95Ms!=1)throw new Exception("Write gap ring bound");
  }
 }
 class StreamResult {
  public string state, monitor, port, error, cleanupError, backend, sourceTiming, timerRequested, timerMode, timerFallbackReason;
  [ScriptIgnore] public string deviceUid; [ScriptIgnore] public bool transportLost, startupTransient;
  public long frames, produced, dropped, keepalives, jpegArrivalAgeSamples, reencodeCount;
  public int writeGapSamples;
  public double rollingUsbFps, writeGapMinMs, writeGapAvgMs, writeGapP95Ms, writeGapMaxMs, jpegArrivalToWriteAvgMs, jpegArrivalToWriteMaxMs;
  public double elapsedSeconds, measuredFps, captureMs, encodeMs, writeMs, maxWriteMs, avgJpegBytes, captureTotalMs, encodeTotalMs, writeTotalMs, rotateMs, rotateTotalMs, sourceFps;
  public int targetFps, captureTargetFps, encoderThreads;
 }
 static class StreamRunner {
  [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
  [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
  static string StatusPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JungleDesktop","status.json"); } }
  public static string Json(StreamResult r) { return new JavaScriptSerializer().Serialize(r); }
  public static void Publish(StreamResult r, Action<string> status) {
   Directory.CreateDirectory(Path.GetDirectoryName(StatusPath));
   File.WriteAllText(StatusPath,Json(r));
   string label = r.state=="streaming" ? "Streaming" : r.state=="connecting" ? "Connecting" : r.state=="stopped" ? "Stopped" : "Error";
   if (status != null) status(label + ": " + r.frames + " sent, " + r.rollingUsbFps.ToString("F1") + " USB-FPS (2s)" + (r.error == null ? "" : " — " + r.error));
  }
  public static StreamResult Run(string device, Rectangle bounds, string port, int angle, int rate, int seconds, string backend, string requestedTimer, int captureOverride, int encoderThreads, string expectedUid, Func<bool> cancelled, Action<string> status, Action firstFrame) {
   var r = new StreamResult { state="connecting", monitor=device, port=port, targetFps=rate, encoderThreads=backend=="wgc"?encoderThreads:0, captureTargetFps=backend=="wgc"?(captureOverride>0?captureOverride:Math.Min(120,Math.Max(rate,60))):rate, backend=backend, sourceTiming=backend=="wgc"?"capture and encoding combined in ffmpeg":"capture, rotate and encode timed separately" };
   NativeSerial serial=null; FramePipeline pipeline=null; WgcPipeline wgc=null; Bitmap rotated=null; Graphics rotatedGraphics=null; bool live=false; bool timerSet=false; var timer=Stopwatch.StartNew(); long lastUpdate=0; var writeMetrics=new WriteMetrics(Stopwatch.Frequency); var senderWait=new SenderWait(requestedTimer,r,Stopwatch.Frequency); var pacer=new SenderPacer(rate,Stopwatch.Frequency,Stopwatch.GetTimestamp,senderWait.Wait);
   try {
    Publish(r,status);
    if (!Protocol.FindPorts().Contains(port)) throw new NativeSerialTransportException("Device is no longer present",1167);
    serial=Protocol.Port(port); string info=Protocol.Probe(serial,cancelled); r.deviceUid=Protocol.DeviceUid(info);
    if(expectedUid!=null && !Protocol.IdentityMatches(expectedUid,r.deviceUid))throw new IOException("Reconnected device identity mismatch; streaming stopped.");
    if (cancelled()) throw new OperationCanceledException();
    byte[] ping=Protocol.Command(0x11); serial.Write(ping,0,ping.Length); live=true;
    timerSet=timeBeginPeriod(1)==0;
    if(backend=="wgc")wgc=new WgcPipeline(bounds,angle,r.captureTargetFps,encoderThreads,cancelled);
    else { rotated=new Bitmap(bounds.Height,bounds.Width,PixelFormat.Format24bppRgb); rotatedGraphics=Graphics.FromImage(rotated); pipeline=new FramePipeline(bounds,device,rate,cancelled); }
    timer.Restart(); long lastPing=0; r.state="streaming";
    while (!cancelled() && (seconds<=0 || timer.ElapsedMilliseconds < seconds*1000L)) {
     if(!pacer.Wait(cancelled) || (seconds>0 && timer.ElapsedMilliseconds>=seconds*1000L))break;
     byte[] jpeg; long arrival=0, encodeStart=Stopwatch.GetTimestamp(), encodeEnd;
     if(wgc!=null) {
      jpeg=wgc.Take(out arrival);
      if(jpeg==null) {
       if(cancelled())break;
       bool exists=false; foreach(Screen screen in Screen.AllScreens)if(screen.DeviceName==device&&screen.Bounds==bounds)exists=true;
       if(!exists)throw new IOException("Selected monitor no longer present");
       if(r.frames==0 && timer.ElapsedMilliseconds>=8000)throw new TimeoutException("WGC produced no first frame within 8 seconds");
       if(timer.ElapsedMilliseconds-lastPing>=1500) { serial.Write(ping,0,ping.Length); r.keepalives++; lastPing=timer.ElapsedMilliseconds; }
       if(timer.ElapsedMilliseconds-lastUpdate>=2000) { r.elapsedSeconds=timer.Elapsed.TotalSeconds;r.measuredFps=r.frames/Math.Max(0.001,r.elapsedSeconds);writeMetrics.Update(r,Stopwatch.GetTimestamp());wgc.Metrics(r);Publish(r,status);lastUpdate=timer.ElapsedMilliseconds; }
       continue;
      }
      encodeStart=Stopwatch.GetTimestamp();
      if(jpeg.Length>90*1024) { using(var stream=new MemoryStream(jpeg)) using(var image=new Bitmap(stream))jpeg=Capture.Jpeg(image); r.reencodeCount++; }
      encodeEnd=Stopwatch.GetTimestamp();
     } else {
      int slot=pipeline.Take(); if(slot<0)break;
      long rotateStart=Stopwatch.GetTimestamp();
      try { Capture.DrawRotated(pipeline.Image(slot),rotatedGraphics,angle); } finally { pipeline.Release(slot); }
      encodeStart=Stopwatch.GetTimestamp(); r.rotateTotalMs+=(encodeStart-rotateStart)*1000.0/Stopwatch.Frequency;
      jpeg=Capture.Jpeg(rotated); encodeEnd=Stopwatch.GetTimestamp();
     }
     byte[] bytes=Protocol.Envelope(jpeg); long writeStart=Stopwatch.GetTimestamp();
     pacer.Sent(writeStart); serial.Write(bytes,0,bytes.Length); long writeEnd=Stopwatch.GetTimestamp();
     writeMetrics.Record(writeStart,arrival);
     double scale=1000.0/Stopwatch.Frequency;
     r.encodeTotalMs+=(encodeEnd-encodeStart)*scale; double write=(writeEnd-writeStart)*scale;
     r.writeTotalMs+=write; r.maxWriteMs=Math.Max(r.maxWriteMs,write);
     r.avgJpegBytes=(r.avgJpegBytes*r.frames+jpeg.Length)/(r.frames+1);
     r.frames++; if(r.frames==1 && firstFrame!=null)firstFrame(); r.rotateMs=r.rotateTotalMs/r.frames; r.encodeMs=r.encodeTotalMs/r.frames; r.writeMs=r.writeTotalMs/r.frames;
     r.elapsedSeconds=timer.Elapsed.TotalSeconds; r.measuredFps=r.frames/Math.Max(0.001,r.elapsedSeconds);
     if(pipeline!=null)pipeline.Metrics(r); else wgc.Metrics(r);
     if (timer.ElapsedMilliseconds-lastPing>=1500) { serial.Write(ping,0,ping.Length); r.keepalives++; lastPing=timer.ElapsedMilliseconds; }
     if (timer.ElapsedMilliseconds-lastUpdate>=2000) { writeMetrics.Update(r,Stopwatch.GetTimestamp());Publish(r,status); lastUpdate=timer.ElapsedMilliseconds; }
    }
    r.state="stopped";
   } catch (OperationCanceledException) { r.state="stopped"; }
   catch (Exception e) { r.state="error"; r.error=e.Message; var transport=e as NativeSerialTransportException; r.transportLost=transport!=null && transport.IsDisconnect; r.startupTransient=!live && (r.transportLost || (transport!=null && transport.Code==32) || e is DeviceResponseTimeoutException); }
   finally {
    senderWait.Dispose();
    if(pipeline!=null) { pipeline.Dispose(); pipeline.Metrics(r); }
    if(wgc!=null) { wgc.Dispose(); wgc.Metrics(r); }
    if(rotatedGraphics!=null)rotatedGraphics.Dispose();
    if(rotated!=null)rotated.Dispose();
    if(timerSet)timeEndPeriod(1);
    if (serial!=null) {
     try { if(serial.IsOpen && live) { serial.Cancelled=delegate { return false; }; byte[] end={255,217,255,217}; serial.Write(end,0,end.Length); byte[] close=Protocol.Command(0x21); serial.Write(close,0,close.Length); } }
     catch(Exception e) { r.cleanupError="Close: "+e.Message; if(r.error==null){r.state="error";r.error=r.cleanupError;var transport=e as NativeSerialTransportException;r.transportLost=transport!=null && transport.IsDisconnect;} }
     try { serial.Dispose(); } catch(Exception e) { r.cleanupError=(r.cleanupError==null?"":r.cleanupError+"; ")+"Dispose: "+e.Message; if(r.error==null){r.state="error";r.error=r.cleanupError;} }
    }
    if(live) { r.elapsedSeconds=timer.Elapsed.TotalSeconds; r.measuredFps=r.frames/Math.Max(0.001,r.elapsedSeconds); if(wgc!=null)wgc.Metrics(r); if(pipeline!=null)pipeline.Metrics(r); }
    writeMetrics.Update(r,Stopwatch.GetTimestamp());
    try { Publish(r,status); } catch(Exception e) { r.state="error"; r.error="Status: "+e.Message; }
   }
   return r;
  }
 }
 class MainForm:Form {
  ComboBox monitors=new ComboBox(),ports=new ComboBox(),rotate=new ComboBox(),backend=new ComboBox();NumericUpDown fps=new NumericUpDown();Button start=new Button(),stop=new Button(),refresh=new Button(),setup=new Button();Label status=new Label();NotifyIcon tray=new NotifyIcon();Thread worker;volatile bool stopping;bool closePending;bool autoWaiting;bool reconnecting;string sessionUid;Stopwatch reconnectClock=new Stopwatch();Stopwatch autoClock=new Stopwatch();System.Windows.Forms.Timer autoTimer=new System.Windows.Forms.Timer();string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JungleDesktop","settings.txt");
  public MainForm(bool auto,bool startInTray) {Text="JungleDesktop";Width=590;Height=300;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;Label a=new Label(){Text="Monitor",Left=15,Top=20,Width=90};monitors.SetBounds(110,16,450,24);monitors.DropDownStyle=ComboBoxStyle.DropDownList;Label b=new Label(){Text="Device",Left=15,Top=55,Width=90};ports.SetBounds(110,51,150,24);ports.DropDownStyle=ComboBoxStyle.DropDownList;refresh.Text="Refresh";refresh.SetBounds(275,50,120,26);refresh.Click+=delegate{RefreshChoices();};Label c=new Label(){Text="Rotation",Left=15,Top=90};rotate.SetBounds(110,86,80,24);rotate.DropDownStyle=ComboBoxStyle.DropDownList;rotate.Items.AddRange(new object[]{"270","90"});rotate.SelectedIndex=0;Label d=new Label(){Text="USB FPS limit",Left=215,Top=90,Width=95};fps.SetBounds(310,86,55,24);fps.Minimum=1;fps.Maximum=120;fps.Value=50;Label be=new Label(){Text="Mode",Left=375,Top=90,Width=45};backend.SetBounds(425,86,100,24);backend.DropDownStyle=ComboBoxStyle.DropDownList;backend.Items.AddRange(new object[]{"wgc","gdi"});backend.SelectedIndex=0;start.Text="Start";start.SetBounds(110,125,100,30);stop.Text="Stop";stop.SetBounds(220,125,100,30);stop.Enabled=false;setup.Text="Setup";setup.SetBounds(330,125,100,30);setup.Click+=delegate{OpenSetup();};start.Click+=delegate{StartStream();};stop.Click+=delegate{StopStream();};status.SetBounds(15,170,550,60);status.Text="Ready";Controls.AddRange(new Control[]{a,monitors,b,ports,refresh,c,rotate,d,fps,be,backend,start,stop,setup,status});tray.Icon=SystemIcons.Application;tray.Text="JungleDesktop";tray.Visible=true;var menu=new ContextMenuStrip();menu.Items.Add("Open",null,delegate{Reveal();});menu.Items.Add("Exit",null,delegate{Close();});tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{Reveal();};Resize+=delegate{if(WindowState==FormWindowState.Minimized)Hide();};FormClosing+=delegate(object sender, FormClosingEventArgs e){if(worker!=null){e.Cancel=true;closePending=true;StopStream();return;}reconnecting=false;autoTimer.Stop();autoTimer.Dispose();tray.Visible=false;tray.Dispose();};RefreshChoices();LoadSettings();autoTimer.Interval=3000;autoTimer.Tick+=delegate{if(reconnecting)TryReconnect();else TryAutostart();};Shown+=delegate{if(startInTray){WindowState=FormWindowState.Minimized;Hide();}if(auto){autoWaiting=true;autoClock.Start();TryAutostart();}}; }
  public void Reveal(){Show();WindowState=FormWindowState.Normal;BringToFront();Activate();}
  void OpenSetup(){
   string wizard=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Setup-Wizard.ps1");
   if(!File.Exists(wizard)){MessageBox.Show("Setup-Wizard.ps1 was not found beside JungleDesktop.exe. Reinstall the application or consult the README.","JungleDesktop Setup",MessageBoxButtons.OK,MessageBoxIcon.Error);return;}
   try {
    string powershell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
    var info=new ProcessStartInfo(powershell,"-NoProfile -ExecutionPolicy Bypass -File \""+wizard+"\"");info.UseShellExecute=false;info.CreateNoWindow=true;info.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
    if(Process.Start(info)==null)throw new IOException("Could not start PowerShell.");
   }catch(Exception e){MessageBox.Show("Could not start Setup: "+e.Message,"JungleDesktop Setup",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  void RefreshChoices(){monitors.Items.Clear();ports.Items.Clear();int candidate=-1,count=0;foreach(Screen s in Screen.AllScreens){monitors.Items.Add(new MonitorItem(s));if(!s.Primary&&s.Bounds.Width==1920&&s.Bounds.Height==462){candidate=monitors.Items.Count-1;count++;}}if(count==1)monitors.SelectedIndex=candidate;try{foreach(string p in Protocol.FindPorts())ports.Items.Add(p);if(ports.Items.Count==1)ports.SelectedIndex=0;}catch(Exception e){status.Text="Device discovery: "+e.Message;}}
  void LoadSettings(){try{if(!File.Exists(config))return;string[] x=File.ReadAllLines(config);if(x.Length<4)return;int defaultMonitor=monitors.SelectedIndex,defaultPort=ports.SelectedIndex;monitors.SelectedIndex=-1;ports.SelectedIndex=-1;for(int i=0;i<monitors.Items.Count;i++)if(((MonitorItem)monitors.Items[i]).Device==x[0])monitors.SelectedIndex=i;for(int i=0;i<ports.Items.Count;i++)if((string)ports.Items[i]==x[1])ports.SelectedIndex=i;if(monitors.SelectedIndex>=0 && (((MonitorItem)monitors.SelectedItem).Bounds.Width!=1920 || ((MonitorItem)monitors.SelectedItem).Bounds.Height!=462))monitors.SelectedIndex=-1;if(monitors.SelectedIndex<0)monitors.SelectedIndex=defaultMonitor;if(ports.SelectedIndex<0)ports.SelectedIndex=defaultPort;if(x[2]=="90")rotate.SelectedIndex=1;if(x.Length>=5 && x[4]=="gdi")backend.SelectedIndex=1;int f;if(int.TryParse(x[3],out f)&&f>=1&&f<=120)fps.Value=f;}catch(Exception e){status.Text="Settings: "+e.Message;}}
  static int Readiness(bool cancelled, bool ready, long elapsedMs) { if(cancelled)return 0; if(elapsedMs>=120000)return 2; return ready ? 1 : 3; }
  public static void TestReadiness() { if(Readiness(true,true,0)!=0 || Readiness(false,true,119999)!=1 || Readiness(false,true,120000)!=2 || Readiness(false,false,119999)!=3 || Readiness(false,false,120000)!=2)throw new Exception("Autostart readiness decision"); }
  void TryAutostart() {
   autoTimer.Stop(); if(!autoWaiting || worker!=null)return;
   RefreshChoices(); LoadSettings();
   bool ready=monitors.SelectedItem!=null && ports.SelectedItem!=null && ((MonitorItem)monitors.SelectedItem).Bounds.Width==1920 && ((MonitorItem)monitors.SelectedItem).Bounds.Height==462;
   int decision=Readiness(!autoWaiting,ready,autoClock.ElapsedMilliseconds);
   if(decision==1) { StartStream(); if(worker==null){autoWaiting=false;NotifyError(status.Text);} }
   else if(decision==2) { autoWaiting=false;stop.Enabled=false;start.Enabled=true;status.Text="Autostart timed out waiting for a matching monitor and device.";NotifyError(status.Text); }
   else if(decision==3) { stop.Enabled=true;start.Enabled=false;status.Text="Autostart: waiting for monitor and device…";autoTimer.Start(); }
  }
  static bool MayReconnect(bool stopped,bool transportLost,bool validated,int frames,bool alreadyRetrying){return !stopped && transportLost && validated && (frames>0||alreadyRetrying);}
  static bool InitialRetry(bool stopped,bool waiting,bool transient,long elapsed){return !stopped && waiting && transient && elapsed<120000;}
  static bool FrameCompletesRetry(long frames){return frames>0;}
  static bool UniquePort(int count){return count==1;}
  public static void TestReconnect(){
   if(!MayReconnect(false,true,true,1,false)||MayReconnect(true,true,true,1,false)||MayReconnect(false,false,true,1,false)||MayReconnect(false,true,false,1,false)||MayReconnect(false,true,true,0,false)||!MayReconnect(false,true,true,0,true))throw new Exception("Reconnect decision");
   if(UniquePort(0)||!UniquePort(1)||UniquePort(2)||Readiness(false,true,120000)!=2)throw new Exception("Reconnect selection or timeout");
   if(!InitialRetry(false,true,true,119999)||InitialRetry(false,true,true,120000)||InitialRetry(true,true,true,0)||InitialRetry(false,true,false,0)||FrameCompletesRetry(0)||!FrameCompletesRetry(1))throw new Exception("Startup retry policy");
   if(!(new NativeSerialTransportException("missing",1167)).IsDisconnect || (new NativeSerialTransportException("busy",32)).IsDisconnect)throw new Exception("Transport classification");
   if(!Protocol.IdentityMatches("one","one")||Protocol.IdentityMatches("one","two")||Protocol.IdentityMatches("one",null)||Protocol.DeviceUid("{\"data\":{\"uid\":\"unit-one\"}}")!="unit-one"||Protocol.DeviceUid("{\"data\":{}}")!=null)throw new Exception("Reconnect identity");
  }
  void PublishWaiting(string message){status.Text=message;try{StreamRunner.Publish(new StreamResult{state=message=="Stopped"?"stopped":"reconnecting",error=null},null);}catch(Exception e){status.Text="Status: "+e.Message;}}
  void TryReconnect(){
   autoTimer.Stop();if(!reconnecting||stopping||worker!=null)return;
   if(reconnectClock.ElapsedMilliseconds>=120000){reconnecting=false;stop.Enabled=false;start.Enabled=true;status.Text="Reconnect timed out; select the device and start again.";NotifyError(status.Text);try{StreamRunner.Publish(new StreamResult{state="error",error=status.Text},null);}catch(Exception e){status.Text+=" Status: "+e.Message;}return;}
   RefreshChoices();LoadSettings();
   if(!UniquePort(ports.Items.Count)){ports.SelectedIndex=-1;PublishWaiting(ports.Items.Count>1?"Reconnect: multiple matching devices; select a device manually.":"Reconnect: waiting for the device…");autoTimer.Start();return;}
   ports.SelectedIndex=0;
   if(monitors.SelectedItem==null){PublishWaiting("Reconnect: waiting for the selected monitor…");autoTimer.Start();return;}
   PublishWaiting("Reconnecting to the device…");StartStream();if(worker==null){reconnecting=false;start.Enabled=true;NotifyError(status.Text);}
  }
  void NotifyError(string message) { tray.BalloonTipTitle="JungleDesktop";tray.BalloonTipText=message;tray.BalloonTipIcon=ToolTipIcon.Error;tray.ShowBalloonTip(10000); }
  void SaveSettings(){Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllLines(config,new string[]{((MonitorItem)monitors.SelectedItem).Device,(string)ports.SelectedItem,(string)rotate.SelectedItem,fps.Value.ToString(),(string)backend.SelectedItem});}
  void SetStatus(string t){if(IsDisposed||Disposing)return;try{BeginInvoke((Action)delegate{status.Text=t;});}catch(InvalidOperationException){}}
  void FirstFrame(){if(IsDisposed||Disposing)return;try{BeginInvoke((Action)delegate{if(!stopping && FrameCompletesRetry(1)){autoWaiting=false;reconnecting=false;}});}catch(InvalidOperationException){}}
  void StartStream(){if(worker!=null)return;if(!reconnecting)sessionUid=null;autoTimer.Stop();if(monitors.SelectedItem==null||ports.SelectedItem==null){status.Text="Select a monitor and a detected device.";return;}MonitorItem m=(MonitorItem)monitors.SelectedItem;if(m.Bounds.Width!=1920||m.Bounds.Height!=462){status.Text="The monitor must be 1920 × 462 pixels.";return;}string port=(string)ports.SelectedItem;int angle=int.Parse((string)rotate.SelectedItem),rate=(int)fps.Value;string selectedBackend=(string)backend.SelectedItem;try{SaveSettings();}catch(Exception e){status.Text="Could not save settings: "+e.Message;return;}stopping=false;start.Enabled=false;stop.Enabled=true;monitors.Enabled=ports.Enabled=rotate.Enabled=backend.Enabled=fps.Enabled=refresh.Enabled=false;worker=new Thread(delegate(){Run(m,port,angle,rate,selectedBackend);});worker.IsBackground=false;worker.Start();}
  void Run(MonitorItem m, string name, int angle, int rate, string selectedBackend) {
   StreamResult result=StreamRunner.Run(m.Device,m.Bounds,name,angle,rate,0,selectedBackend,"precise",0,1,reconnecting?sessionUid:null,delegate { return stopping; },SetStatus,FirstFrame);
   if (!IsDisposed && !Disposing) try {
    BeginInvoke((Action)delegate {
     worker=null; start.Enabled=true; stop.Enabled=false;
     monitors.Enabled=ports.Enabled=rotate.Enabled=backend.Enabled=fps.Enabled=refresh.Enabled=true;
     if(closePending) { Close(); return; }
     if(result.frames>0 && result.deviceUid!=null)sessionUid=result.deviceUid;
     if(MayReconnect(stopping,result.transportLost || (reconnecting && result.startupTransient),sessionUid!=null,(int)Math.Min(result.frames,int.MaxValue),reconnecting)) {
      if(!reconnecting){reconnecting=true;reconnectClock.Restart();}autoWaiting=false;stop.Enabled=true;start.Enabled=false;PublishWaiting("Device connection lost; waiting to reconnect.");autoTimer.Start();
     } else if(InitialRetry(stopping,autoWaiting,result.startupTransient,autoClock.ElapsedMilliseconds)) {
      stop.Enabled=true;start.Enabled=false;PublishWaiting("Autostart: waiting for the device…");autoTimer.Start();
     } else if(reconnecting && !stopping && result.error!=null) {
      reconnecting=false;status.Text=result.error;NotifyError(status.Text);
     } else {reconnecting=false;autoWaiting=false;if(result.error!=null&&!stopping){if(result.transportLost && sessionUid==null)status.Text=result.error+"; automatic reconnect unavailable because device identity is missing.";NotifyError(status.Text);}}

    });
   } catch (InvalidOperationException) { }
  }
  void StopStream() { autoWaiting=false;reconnecting=false;autoTimer.Stop();stopping=true; stop.Enabled=false; start.Enabled=worker==null;status.Text=worker==null?"Stopped":"Stopping…"; if(worker==null)PublishWaiting("Stopped"); }
  class MonitorItem {public string Device;public Rectangle Bounds;bool primary;public MonitorItem(Screen s){Device=s.DeviceName;Bounds=s.Bounds;primary=s.Primary;}public override string ToString(){return Device+"  "+Bounds.Width+" × "+Bounds.Height+" @ "+Bounds.X+","+Bounds.Y+(primary?" (primary)":"");}}
 }
 static class Program {
  [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
  static string Arg(string[] a,string key){for(int i=0;i<a.Length-1;i++)if(a[i]==key)return a[i+1];return null;}
  static void Output(string s,string file){if(file!=null)File.WriteAllText(file,s);else {try{AttachConsole(-1);Console.WriteLine(s);}catch{}}}
  [DllImport("kernel32.dll")]static extern bool AttachConsole(int pid);
  [STAThread] static int Main(string[] args){SetProcessDPIAware();string output=Arg(args,"--output");try{if(Array.IndexOf(args,"--version")>=0){Output("JungleDesktop 1.0.1",output);return 0;}if(Array.IndexOf(args,"--self-test")>=0){MainForm.TestReadiness();MainForm.TestReconnect();SenderPacer.SelfTest();WriteMetrics.SelfTest();Capture.TestRotation();FramePipeline.SelfTest();JpegStream.SelfTest();Protocol.ValidateInfo("{\"cmd\":\"info\",\"data\":{\"model\":\"D215-NOR-FL7707N-9.16inch-hor\",\"version\":\"3.2\",\"width\":1920,\"height\":462}}");byte[] c=Protocol.Command(0x11);if(BitConverter.ToString(c)!="55-AA-07-00-11-17-01")throw new Exception("command vector");byte[] e=Protocol.Envelope(new byte[]{255,216,255,217});if(BitConverter.ToString(e)!="04-00-00-00-FF-D8-FF-D9-B3-03")throw new Exception("envelope vector: "+BitConverter.ToString(e));using(Bitmap b=new Bitmap(462,1920)){byte[] jpg=Capture.Jpeg(b);using(Image img=Image.FromStream(new MemoryStream(jpg)))if(img.Width!=462||img.Height!=1920)throw new Exception("JPEG dimensions");}Output("PASS: reconnect decisions and identity, buffered JPEG reader fragmentation and limits, sender pacing, write timing and rolling FPS, autostart readiness and cancellation, JPEG stream parser, bounded pipeline and stop, rotation 90/270 equivalence, nested device info, command vector, envelope checksum, JPEG baseline 4:2:0, dimensions and size",output);return 0;}if(Array.IndexOf(args,"--list-monitors")>=0){var b=new StringBuilder();foreach(Screen s in Screen.AllScreens)b.AppendLine(s.DeviceName+" "+s.Bounds+" primary="+s.Primary);Output(b.ToString(),output);return 0;}if(Array.IndexOf(args,"--stream-test")>=0){
    string port=Arg(args,"--port"), name=Arg(args,"--monitor"), chosenBackend=Arg(args,"--backend")??"wgc"; int seconds, angle, target=50;
    if(chosenBackend!="wgc"&&chosenBackend!="gdi")throw new Exception("Backend must be wgc or gdi");
    if(Array.IndexOf(args,"--timer")>=0 && Arg(args,"--timer")==null)throw new Exception("Specify timer sleep or precise");
    if(Array.IndexOf(args,"--capture-fps")>=0 && Arg(args,"--capture-fps")==null)throw new Exception("Specify capture fps 60-120");
    string requestedTimer=Arg(args,"--timer")??"precise";if(requestedTimer!="sleep"&&requestedTimer!="precise")throw new Exception("Timer must be sleep or precise");
    if(Array.IndexOf(args,"--encoder-threads")>=0 && Arg(args,"--encoder-threads")==null)throw new Exception("Specify encoder threads 1 or 2");
    string encoderArg=Arg(args,"--encoder-threads");int encoderThreads=1;if(encoderArg!=null && (!int.TryParse(encoderArg,out encoderThreads)||(encoderThreads!=1&&encoderThreads!=2)||chosenBackend!="wgc"))throw new Exception("Encoder threads must be 1 or 2 and require WGC");
    string captureArg=Arg(args,"--capture-fps");int captureOverride=0;if(captureArg!=null && (!int.TryParse(captureArg,out captureOverride)||captureOverride<60||captureOverride>120||chosenBackend!="wgc"))throw new Exception("Capture fps must be 60-120 and requires WGC");
    string fpsArg=Arg(args,"--fps"); if(fpsArg!=null && (!int.TryParse(fpsArg,out target)||target<1||target>120))throw new Exception("Specify fps 1-120");
    if(!int.TryParse(Arg(args,"--seconds"),out seconds)||seconds<1||seconds>60 || !int.TryParse(Arg(args,"--rotation"),out angle)||(angle!=90&&angle!=270)) throw new Exception("Specify seconds 1-60 and rotation 90 or 270");
    Screen selected=null; foreach(Screen screen in Screen.AllScreens)if(screen.DeviceName==name)selected=screen;
    if(selected==null||selected.Bounds.Width!=1920||selected.Bounds.Height!=462)throw new Exception("Specified 1920x462 monitor not found");
    if(port==null||!Protocol.FindPorts().Contains(port))throw new Exception("Port is not a matching VID/PID device");
    StreamResult result=StreamRunner.Run(name,selected.Bounds,port,angle,target,seconds,chosenBackend,requestedTimer,captureOverride,encoderThreads,null,delegate{return false;},null,null);
    Output(StreamRunner.Json(result),output); return result.error==null&&result.frames>0?0:1;
   }if(Array.IndexOf(args,"--probe")>=0){string p=Arg(args,"--port");if(p==null||!Protocol.FindPorts().Contains(p))throw new Exception("Port is not a matching VID/PID device");using(var serial=Protocol.Port(p))Output(Protocol.Probe(serial),output);return 0;}bool created;using(var guiMutex=new Mutex(true,@"Local\JungleDesktop.Gui",out created)) { string eventName=@"Local\JungleDesktop.Reveal."+WindowsIdentity.GetCurrent().User.Value;
    if(!created) { for(int attempt=0;attempt<30;attempt++){try{using(var existing=EventWaitHandle.OpenExisting(eventName)){existing.Set();return 0;}}catch(WaitHandleCannotBeOpenedException){Thread.Sleep(100);}}MessageBox.Show("JungleDesktop is already running, but could not be contacted. Open it from the notification area.","JungleDesktop",MessageBoxButtons.OK,MessageBoxIcon.Information);return 1; }
    using(var revealEvent=new EventWaitHandle(false,EventResetMode.AutoReset,eventName)) {
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(var form=new MainForm(Array.IndexOf(args,"--autostart")>=0,Array.IndexOf(args,"--tray")>=0)) {
      var handle=form.Handle;
      RegisteredWaitHandle registration=ThreadPool.RegisterWaitForSingleObject(revealEvent,delegate(object state,bool timedOut){try{if(!form.IsDisposed&&!form.Disposing)form.BeginInvoke((Action)delegate{if(!form.IsDisposed&&!form.Disposing)form.Reveal();});}catch(InvalidOperationException){}},null,-1,false);
      try{Application.Run(form);}finally{registration.Unregister(null);}
     }
    }
    return 0; }}catch(Exception e){Output("ERROR: "+e.Message,output);if(output==null && Array.IndexOf(args,"--self-test")<0 && Array.IndexOf(args,"--probe")<0 && Array.IndexOf(args,"--stream-test")<0 && Array.IndexOf(args,"--list-monitors")<0)MessageBox.Show(e.Message,"JungleDesktop error",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}}
 }
}
