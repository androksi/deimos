# Helpers to drive and photograph only the Deimos windows.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Collections.Generic; using System.Drawing; using System.Runtime.InteropServices; using System.Text;
public static class Win {
  delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32")] public static extern bool SetProcessDPIAware();
  public struct R { public int L, T, Right, B; }
  public static List<string> List(int pid) { var l = new List<string>(); EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { var s = new StringBuilder(200); GetWindowText(h, s, 200); R r; GetWindowRect(h, out r); l.Add(h.ToInt64() + "|" + s + "|" + r.L + "," + r.T + "," + (r.Right - r.L) + "," + (r.B - r.T)); } return true; }, IntPtr.Zero); return l; }
  public static void Shot(long h, string file) { R r; GetWindowRect(new IntPtr(h), out r); using (var b = new Bitmap(r.Right - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.SteelBlue); var dc = g.GetHdc(); PrintWindow(new IntPtr(h), dc, 2); g.ReleaseHdc(dc); } b.Save(file); } }
}
'@
[void][Win]::SetProcessDPIAware()
function Get-DeimosWindow([int]$ProcessId) { [Win]::List($ProcessId) | ForEach-Object { $p = $_ -split '\|'; [pscustomobject]@{ Handle = [long]$p[0]; Title = $p[1]; Rect = $p[2] } } }
function Get-Element([long]$Handle, [string]$Id) {
  $root = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handle)
  $c = New-Object Windows.Automation.OrCondition (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::AutomationIdProperty), $Id), (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Id)
  $root.FindFirst('Descendants', $c)
}
function Invoke-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Select-ComboItem($Combo, [string]$Name) {
  $Combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 300
  $c = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $Name
  $i = $Combo.FindFirst('Descendants', $c)
  if (-not $i) { throw "no item $Name" }
  $i.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
  Start-Sleep -Milliseconds 200
  try { $Combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch {}
}
function Get-CaptionText([long]$Handle) {
  $c = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty), ([Windows.Automation.ControlType]::Text)
  ([Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handle).FindAll('Descendants', $c) | ForEach-Object { $_.Current.Name }) -join ' / '
}
