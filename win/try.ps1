# Runs the built app on a real desktop with a simulated mouse and saves pictures of the screen. For GitHub's Windows machine.
param($exe, $to)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path $exe).Path
$to = (New-Item -ItemType Directory -Force $to).FullName
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace W -Name U -MemberDefinition @'
[DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32")] public static extern void mouse_event(uint flags, int x, int y, int data, nint extra);
[DllImport("user32")] public static extern bool SetProcessDPIAware();
[DllImport("user32")] public static extern bool MoveWindow(nint w, int x, int y, int cx, int cy, bool paint);
[DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowExW(nint parent, nint after, string cls, string title);
[DllImport("user32")] public static extern bool GetWindowRect(nint w, out System.Drawing.Rectangle r);
[DllImport("user32")] public static extern bool IsWindowVisible(nint w);
[DllImport("user32")] public static extern nint GetForegroundWindow();
[DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint w, out uint process);
[DllImport("user32")] public static extern bool PostMessageW(nint w, uint message, nint a, nint b);
[DllImport("user32")] public static extern bool SystemParametersInfoW(uint what, uint on, nint p, uint how);
'@ -ReferencedAssemblies System.Drawing.Primitives
[W.U]::SetProcessDPIAware() | Out-Null
[W.U]::SystemParametersInfoW(37, 1, 0, 2) | Out-Null # show windows while they are dragged, as on any PC; a server draws a frame only
function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($i); $g.CopyFromScreen(0, 0, 0, 0, $i.Size); $i.Save("$to/$name.png"); $g.Dispose(); $i.Dispose()
}
# Moves the pointer there in small steps, as a hand would. mouse_event makes the raw input that the app listens to.
$script:x = 500; $script:y = 400
function Glide($tx, $ty, $steps = 30) {
  $fx = $script:x; $fy = $script:y
  for ($i = 1; $i -le $steps; $i++) { [W.U]::SetCursorPos([int]($fx + ($tx - $fx) * $i / $steps), [int]($fy + ($ty - $fy) * $i / $steps)) | Out-Null; Start-Sleep -Milliseconds 16 }
  $script:x = $tx; $script:y = $ty
}
function Down { [W.U]::mouse_event(2, 0, 0, 0, 0) }
function Up { [W.U]::mouse_event(4, 0, 0, 0, 0) }
function Windows { $w = 0; while (($w = [W.U]::FindWindowExW(0, $w, [NullString]::Value, 'Cat Cursor')) -ne 0) { if ([W.U]::IsWindowVisible($w)) { $w } } }

$t = [W.U]::FindWindowExW(0, 0, 'CASCADIA_HOSTING_WINDOW_CLASS', [NullString]::Value); if ($t -ne 0) { [W.U]::MoveWindow($t, 90, 60, 900, 600, $true) | Out-Null } # off the desktop icons
$bg = Start-Process notepad -PassThru; Start-Sleep 2
$note = [W.U]::GetForegroundWindow(); [W.U]::MoveWindow($note, 300, 150, 400, 300, $true) | Out-Null
$key = 'HKCU:\Software\CatCursor'
[W.U]::SetCursorPos(500, 400) | Out-Null
$app = Start-Process $exe -PassThru
Start-Sleep 9; "windows: $(@(Windows).Count), foreground still the other app: $([W.U]::GetForegroundWindow() -eq $note)"; Shot '1-follows'
$cpu = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 5; $app.Refresh(); "CPU sitting: $([math]::Round(($app.TotalProcessorTime.TotalSeconds - $cpu) / 5 * 100, 1))% of one core, memory $([int]($app.WorkingSet64 / 1MB)) MB"
Down; Start-Sleep -Milliseconds 150; Shot '2-click'; Up
Glide 150 550; Shot '3-runs'; Start-Sleep 2
# Drag the right border of the other window.
$r = New-Object System.Drawing.Rectangle; [W.U]::GetWindowRect($note, [ref]$r) | Out-Null # Width and Height hold right and bottom
$edge = $r.Width - 5; "other window right border at $edge"
Glide $edge 300; Start-Sleep -Milliseconds 700; Down; Start-Sleep -Milliseconds 100; Glide ($edge + 150) 300 60; Shot '4-tug'; Start-Sleep 1; Shot '5-tug-rest'; Up
[W.U]::GetWindowRect($note, [ref]$r) | Out-Null; "right border after the drag: $($r.Width - 5)"; Start-Sleep 1
# Carry a desktop icon, over a window that hides the picture Windows drags along.
Glide 38 105; Start-Sleep 1; Down; Start-Sleep -Milliseconds 200; Glide 300 100 40; Start-Sleep -Milliseconds 500; Shot '5b-file'; Glide 600 25; Up; Start-Sleep -Milliseconds 400; Shot '5c-file-delivered'
# A right click on the tray icon, sent straight to the window behind it because Windows 11 hides new icons. Then the last item, "Thoát".
Glide 700 600
$w = 0; $id = [uint32]0; while (($w = [W.U]::FindWindowExW(0, $w, [NullString]::Value, [NullString]::Value)) -ne 0) { [W.U]::GetWindowThreadProcessId($w, [ref]$id) | Out-Null; if ($id -eq $app.Id) { [W.U]::PostMessageW($w, 0x800, 0, 0x205) | Out-Null } }
Start-Sleep 1; Shot '5d-menu'
if ($app.HasExited) { throw 'the app stopped' }
$w = 0; while (($w = [W.U]::FindWindowExW(0, $w, [NullString]::Value, [NullString]::Value)) -ne 0) {
  [W.U]::GetWindowThreadProcessId($w, [ref]$id) | Out-Null; [W.U]::GetWindowRect($w, [ref]$r) | Out-Null
  if ($id -eq $app.Id -and [W.U]::IsWindowVisible($w) -and ($r.Width - $r.X) -ne 220) { break }
}
Glide ($r.X + 60) ($r.Height - 14); Start-Sleep -Milliseconds 300; Down; Up; Start-Sleep -Milliseconds 500; Shot '5e-leaves'
if (-not $app.WaitForExit(4000)) { Stop-Process $app; throw 'the menu did not quit the app' }
"left by the menu, exit code $($app.ExitCode)"

# On its own, with every toy.
New-Item $key -Force | Out-Null; Set-ItemProperty $key roams 1 -Type DWord; Set-ItemProperty $key toys @('yarn', 'mouse', 'feather', 'box', 'bowl') -Type MultiString; Set-ItemProperty $key muted 1 -Type DWord
Glide 700 200
$app = Start-Process $exe -PassThru; Start-Sleep 4; "windows with toys: $(@(Windows).Count)"; Shot '6-alone'
# Pick the cat up: its window is the largest but one, 220 by 170 points.
$cat = Windows | Where-Object { [W.U]::GetWindowRect($_, [ref]$r) | Out-Null; ($r.Width - $r.X) -eq 220 -and ($r.Height - $r.Y) -eq 170 }
# It may run off while the pointer is on its way, so a try counts only if it was still there when the button went down.
$lifted = 0; $fair = 0
for ($try = 0; $try -lt 60 -and $fair -lt 4; $try++) {
  [W.U]::GetWindowRect($cat, [ref]$r) | Out-Null; $was = $r; Start-Sleep -Milliseconds 300; [W.U]::GetWindowRect($cat, [ref]$r) | Out-Null
  if ($was -ne $r -or $r.X -lt 0 -or $r.Y -lt 0) { continue }
  $script:x = $r.X + 110; $script:y = $r.Y + 112; [W.U]::SetCursorPos($script:x, $script:y) | Out-Null; Start-Sleep -Milliseconds 100
  Down; [W.U]::GetWindowRect($cat, [ref]$r) | Out-Null; $there = $was -eq $r
  if (-not $there) { Up; continue }
  $fair++; $tx = 512 + 60 * $fair; Start-Sleep -Milliseconds 100; Glide $tx 420 30; Shot "7-lifted-$fair"; Up; Start-Sleep 1
  [W.U]::GetWindowRect($cat, [ref]$r) | Out-Null; $ok = [math]::Abs($r.X + 110 - $tx) -le 2 -and [math]::Abs($r.Y + 130 - 470) -le 2; if ($ok) { $lifted++ }
  "put down at $tx, 420: feet at $($r.X + 110), $($r.Y + 130)"
}
"lifted $lifted of $fair"; if ($fair -eq 0 -or $lifted -ne $fair) { throw 'the cat could not be picked up' }
$cpu = $app.TotalProcessorTime.TotalSeconds; for ($i = 0; $i -lt 3; $i++) { Start-Sleep 4; Shot "9-alone-$i" }; $app.Refresh(); "CPU alone: $([math]::Round(($app.TotalProcessorTime.TotalSeconds - $cpu) / 12 * 100, 1))% of one core, memory $([int]($app.WorkingSet64 / 1MB)) MB"
if ($app.HasExited) { throw 'the app stopped' }
Stop-Process $app; Stop-Process $bg -ErrorAction SilentlyContinue; Remove-Item $key -Recurse
