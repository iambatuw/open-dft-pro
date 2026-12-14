# Run after build.ps1. The window is never shown, so Loaded cannot start device scans.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$exe = Join-Path $PSScriptRoot '..\release\OpenDFT.exe'
$null = [Reflection.Assembly]::LoadFrom((Resolve-Path $exe).Path)
$window = [OpenDFT.MainWindow]::new()
$type = $window.GetType()
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$tabs = $type.GetMethod('GetSubTabsForBrand', [Reflection.BindingFlags]'Static,NonPublic')
$count = 0

function Test-WorkspaceLayout([string]$name) {
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $viewer = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child
    foreach ($width in 1200,780,980) {
        $root = $window.Content
        $root.Measure([Windows.Size]::new($width,560))
        $root.Arrange([Windows.Rect]::new(0,0,$width,560))
        $root.UpdateLayout()
        if ($null -eq $viewer.Content -or $viewer.ActualWidth -lt 1) { throw "Missing view: $name" }
        if ($viewer.HorizontalScrollBarVisibility -eq 'Disabled' -and $viewer.Content.ActualWidth -gt $viewer.ViewportWidth + 1) {
            throw "Overflow: $name at $width"
        }
        $script:count++
    }
}

try {
    foreach ($brand in [Enum]::GetValues([OpenDFT.BrandTab])) {
        $type.GetField('_activeBrand',$flags).SetValue($window,$brand)
        $type.GetMethod('UpdateBrandTabStyles',$flags).Invoke($window,@())
        foreach ($name in $tabs.Invoke($null,@($brand))) {
            $type.GetField('_activeSubTab',$flags).SetValue($window,$name)
            $type.GetMethod('RebuildSubTabs',$flags).Invoke($window,@())
            if ($brand -eq 'Xiaomi' -and $name -eq 'Xiaomi Special') {
                foreach ($tab in 'Security Tools','QCN Tool','Mi Asistan','Partition / Slot','Apk Manager') {
                    $type.GetField('_activeNestedTab',$flags).SetValue($window,$tab)
                    Test-WorkspaceLayout "$brand / $name / $tab"
                }
            } elseif ($brand -eq 'Xiaomi' -and $name -eq 'Fastboot') {
                foreach ($tab in 'Services','Fastboot Flash') {
                    $type.GetField('_xiaomiFastbootNestedTab',$flags).SetValue($window,$tab)
                    Test-WorkspaceLayout "$brand / $name / $tab"
                }
            } else {
                Test-WorkspaceLayout "$brand / $name"
            }
        }
    }
    # Exercise only actions that exit locally when both device collections are empty.
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Xiaomi)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Xiaomi Special')
    $type.GetField('_activeNestedTab',$flags).SetValue($window,'QCN Tool')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $view = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $tools = $view.Children[0].Children[1].Children[0].Content.Children
    $actions = $view.Children[1].Children[1].Child.Content.Children[1].Children
    $log = $type.GetField('_logBox',$flags).GetValue($window).Document
    function Test-OfflineButton($button, $label, $expected) {
        if ([System.Windows.Automation.AutomationProperties]::GetName($button) -ne $label) { throw "Unexpected button at $label" }
        $log.Blocks.Clear()
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
        if (!$message.Contains($expected)) { throw "Unexpected offline behavior for $label" }
    }
    Test-OfflineButton $tools[0] 'Read Info [adb]' 'No ADB device'
    Test-OfflineButton $tools[1] 'Read Info [Diag]' 'Scan PORT'
    Test-OfflineButton $actions[0] 'READ QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[2] 'WRITE QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[3] 'Compare with phone' 'Diagnostics COM port'
    $twrp = $view.Children[0].Children[1].Children[1].Content.Children
    if ($twrp[0].IsEnabled -or $twrp[1].IsEnabled) { throw 'Unverified EFS reset enabled' }
    Test-OfflineButton $twrp[3] 'Backup EFS' 'TWRP recovery'
    Test-OfflineButton $twrp[5] 'Restore EFS' 'TWRP recovery'
    $progress = $type.GetField('_progressText',$flags).GetValue($window)
    foreach ($failed in $true,$false) {
        $type.GetMethod('StartOperationRaw',$flags).Invoke($window,@('Test',$false))
        $type.GetMethod('EndOperation',$flags).Invoke($window,@($failed))
        $expected = if ($failed) { 'Failed' } else { '100%' }
        if ($progress.Text -ne $expected) { throw "Wrong progress state: $expected" }
    }
    $fastboot = [OpenDFT.FastbootDevice]::new()
    $fastboot.Serial = 'SIMULATED'
    $type.GetField('_fastbootDevices',$flags).GetValue($window).Add($fastboot)
    $portList = $type.GetField('_portCombo',$flags).GetValue($window)
    $null = $portList.Items.Add('Test Fastboot')
    $null = $portList.Items.Add('Test COM')
    $portList.SelectedIndex = 1
    $selected = $type.GetMethod('SelectedFastbootSerial',$flags)
    if ($null -ne $selected.Invoke($window,@())) { throw 'COM selection targeted a Fastboot device' }
    $portList.SelectedIndex = 0
    if ($selected.Invoke($window,@()) -ne 'SIMULATED') { throw 'Fastboot selection failed' }
    $devices = $type.GetField('_comPorts',$flags).GetValue($window)
    foreach ($id in 'VID_05C6&PID_9008','VID_05C6&PID_9091','VID_0E8D&PID_0003') {
        $device = [OpenDFT.ComPortInfo]::new()
        $device.PnpDeviceId = "USB\$id"
        $device.Name = $id
        $devices.Add($device)
    }
    $scanner = $type.GetMethod('BuildPortScanner',$flags)
    $edlStatus = $scanner.Invoke($window,@($false)).Children[1].Text
    $mtkStatus = $scanner.Invoke($window,@($true)).Children[1].Text
    if ($edlStatus -notmatch '9008' -or $edlStatus -match '9091|0E8D') { throw 'EDL port filter mismatch' }
    if ($mtkStatus -notmatch '0E8D' -or $mtkStatus -match '05C6') { throw 'MediaTek port filter mismatch' }
    $mi = $type.GetMethod('BuildNestedMiAssistantView',$flags).Invoke($window,@())
    if ($mi.Children[2].Visibility -ne 'Collapsed') { throw 'ZIP picker visible before choosing sideload' }
    $mi.Children[0].Children[5].IsChecked = $true
    if ($mi.Children[2].Visibility -ne 'Visible') { throw 'ZIP picker missing for sideload' }
    $qcn = $type.GetMethod('BuildNestedQcnToolView',$flags).Invoke($window,@())
    $options = $qcn.Content.Children[0].Children
    $options[2].IsChecked = $true
    if ($options[1].IsChecked) { throw 'Overlapping QCN filters' }
    $options[1].IsChecked = $true
    if ($options[2].IsChecked) { throw 'Overlapping QCN filters' }
    $apk = $type.GetMethod('BuildNestedApkManagerView',$flags).Invoke($window,@())
    $list = $apk.Children[1]
    $buttons = $apk.Children[2].Children
    $null = $list.Items.Add('org.example.first')
    $null = $list.Items.Add('org.example.second')
    $list.SelectAll()
    if ($buttons[2].Content -ne 'Backup Mass App (2)' -or !$buttons[2].IsEnabled -or $buttons[0].IsEnabled -or $buttons[1].IsEnabled -or $buttons[3].IsEnabled) {
        throw 'Unsafe multiple APK selection'
    }
    $list.UnselectAll()
    if ($buttons[2].IsEnabled) { throw 'Backup enabled with empty selection' }
    $list.SelectedIndex = 0
    if ($buttons[2].Content -ne 'Backup APK' -or !$buttons[3].IsEnabled) { throw 'Single APK selection failed' }
    Write-Output "Passed $count WPF layout checks, 7 offline button checks, progress, target selection, EDL/MTK ports, Mi Assistant, QCN filters, EFS controls and APK multi-select."
} finally {
    $window.Close()
}
