# Compila tools/glass.hlsl para Assets/glass.ps com o compilador que já vem no Windows.
$dir = Split-Path $PSScriptRoot
Add-Type @"
using System; using System.IO; using System.Runtime.InteropServices; using System.Text;
public static class Hlsl {
  [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr n, string name, IntPtr def, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
  static byte[] Read(IntPtr blob) {
    var vt = Marshal.ReadIntPtr(blob);
    var ptr = ((Get)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 3 * IntPtr.Size), typeof(Get)))(blob);
    var len = ((Get)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 4 * IntPtr.Size), typeof(Get)))(blob).ToInt32();
    var b = new byte[len]; Marshal.Copy(ptr, b, 0, len); return b; }
  [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Get(IntPtr self);
  public static void Build(string from, string to) {
    var s = File.ReadAllBytes(from); IntPtr code, err;
    if (D3DCompile(s, (IntPtr)s.Length, from, IntPtr.Zero, IntPtr.Zero, "main", "ps_3_0", 0, 0, out code, out err) != 0) throw new Exception(Encoding.ASCII.GetString(Read(err)));
    File.WriteAllBytes(to, Read(code)); }
}
"@
[Hlsl]::Build("$dir\tools\glass.hlsl", "$dir\Assets\glass.ps")
"glass.ps: $((Get-Item "$dir\Assets\glass.ps").Length) bytes"
