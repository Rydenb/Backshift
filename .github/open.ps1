# Opens the app without a second desktop and takes pictures, to see that it starts and looks right on Windows.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public struct Edges { public int Left, Right, Top, Bottom; }
public struct Box { public int Left, Top, Right, Bottom; }
public static class Win {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, out Box b);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
  [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr w, ref Edges e);
}
'@
[void][Win]::SetProcessDPIAware()
$app = Start-Process out/Backshift.exe --preview -PassThru

function Save-Picture($name) {
  $box = New-Object Box
  [void][Win]::GetWindowRect($app.MainWindowHandle, [ref]$box)
  $picture = New-Object System.Drawing.Bitmap ($box.Right - $box.Left), ($box.Bottom - $box.Top)
  $graphics = [System.Drawing.Graphics]::FromImage($picture)
  $graphics.CopyFromScreen($box.Left, $box.Top, 0, 0, $picture.Size)
  $file = New-Object System.IO.MemoryStream
  $picture.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
  # In the log as text, because that needs no storage. Paste it after "data:image/png;base64," in a browser to see it.
  Write-Host "::group::Picture: $name"
  Write-Host ([Convert]::ToBase64String($file.ToArray()))
  Write-Host '::endgroup::'
}

for ($i = 0; $i -lt 30; $i++) {
  Start-Sleep 1
  $app.Refresh()
  if ($app.HasExited) { throw "Backshift closed by itself with code $($app.ExitCode)" }
  if ($app.MainWindowHandle -ne 0) { break }
}
if ($app.MainWindowHandle -eq 0) { throw 'No window appeared' }
[void][Win]::SetForegroundWindow($app.MainWindowHandle)
Start-Sleep 2
Save-Picture window

# What tools for see-through windows do. The app should look the same.
$all = New-Object Edges
$all.Left = $all.Right = $all.Top = $all.Bottom = -1
[void][Win]::DwmExtendFrameIntoClientArea($app.MainWindowHandle, [ref]$all)
Start-Sleep 2
Save-Picture window-see-through
$app.Kill()
