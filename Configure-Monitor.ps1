param([switch]$Apply,[ValidateSet(60,120)][int]$RefreshRate=120)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class JungleMonitor {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 public struct Device {
  public int cb;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Description;
  public int Flags;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Id;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Key;
 }
 [StructLayout(LayoutKind.Explicit, CharSet=CharSet.Unicode, Size=220)]
 public struct Mode {
  [FieldOffset(68)] public ushort Size;
  [FieldOffset(72)] public uint Fields;
  [FieldOffset(76)] public int X;
  [FieldOffset(80)] public int Y;
  [FieldOffset(84)] public uint Orientation;
  [FieldOffset(168)] public uint Bits;
  [FieldOffset(172)] public uint Width;
  [FieldOffset(176)] public uint Height;
  [FieldOffset(180)] public uint Flags;
  [FieldOffset(184)] public uint Frequency;
 }
 [DllImport("user32.dll", CharSet=CharSet.Unicode)]
 public static extern bool EnumDisplayDevices(string name,uint index,ref Device d,uint flags);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)]
 public static extern bool EnumDisplaySettings(string name,int index,ref Mode mode);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)]
 public static extern int ChangeDisplaySettingsEx(string name,ref Mode mode,IntPtr hwnd,uint flags,IntPtr param);
 public static Device[] List() {
  var list=new System.Collections.Generic.List<Device>();
  for(uint i=0;;i++){Device d=new Device();d.cb=Marshal.SizeOf(d);if(!EnumDisplayDevices(null,i,ref d,0))break;list.Add(d);}return list.ToArray();
 }
 public static Mode Current(string name){Mode m=new Mode();m.Size=220;EnumDisplaySettings(name,-1,ref m);return m;}
 public static Mode Find(string name,int hz){
  for(int i=0;;i++){Mode m=new Mode();m.Size=220;if(!EnumDisplaySettings(name,i,ref m))break;if(m.Width==1920&&m.Height==462&&m.Bits==32&&m.Frequency==hz)return m;}
  throw new Exception("1920 x 462 at requested refresh rate not advertised by virtual driver");
 }
}
'@
$devices=[JungleMonitor]::List()
foreach($d in $devices){$m=[JungleMonitor]::Current($d.Name);[PSCustomObject]@{name=$d.Name;description=$d.Description;active=([bool]($d.Flags -band 1));primary=([bool]($d.Flags -band 4));x=$m.X;y=$m.Y;width=$m.Width;height=$m.Height} | ConvertTo-Json -Compress}
if($Apply){
    $target=@($devices | Where-Object Description -eq 'Virtual Display Driver')
    $primary=@($devices | Where-Object { $_.Flags -band 4 })
    if($target.Count -ne 1 -or $primary.Count -ne 1){throw 'Could not identify exactly one virtual and one primary monitor; no changes made.'}
    if($target[0].Name -eq $primary[0].Name){throw 'The virtual monitor is the primary display; no changes made.'}
    $mode=[JungleMonitor]::Find($target[0].Name,$RefreshRate)
    $main=[JungleMonitor]::Current($primary[0].Name)
    $mode.X=$main.X+[int](($main.Width-1920)/2);$mode.Y=$main.Y+[int]$main.Height
    $mode.Fields=0x5C0020
    $test=[JungleMonitor]::ChangeDisplaySettingsEx($target[0].Name,[ref]$mode,[IntPtr]::Zero,2,[IntPtr]::Zero)
    if($test -ne 0){throw "Windows rejected the mode: $test"}
    $applied=[JungleMonitor]::ChangeDisplaySettingsEx($target[0].Name,[ref]$mode,[IntPtr]::Zero,1,[IntPtr]::Zero)
    if($applied -ne 0){throw "Windows failed to apply the mode: $applied"}
    $readback=[JungleMonitor]::Current($target[0].Name)
    if($readback.Width -ne 1920 -or $readback.Height -ne 462 -or $readback.X -ne $mode.X -or $readback.Y -ne $mode.Y -or $readback.Frequency -ne $RefreshRate){throw 'Display readback failed'}
    [PSCustomObject]@{ok=$true;device=$target[0].Name;width=$readback.Width;height=$readback.Height;refreshRate=$readback.Frequency;x=$readback.X;y=$readback.Y} | ConvertTo-Json
}
