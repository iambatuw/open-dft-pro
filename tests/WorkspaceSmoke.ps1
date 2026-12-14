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
    Test-OfflineButton $tools[2] 'Enable Diag' 'authorized ADB device'
    if ($tools[2].ContextMenu.Items[0].Header -ne 'Smart Test Config') { throw 'Direct Smart Test entry missing' }
    Test-OfflineButton $actions[0] 'READ QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[2] 'WRITE QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[3] 'Compare with phone' 'Diagnostics COM port'
    $twrp = $view.Children[0].Children[1].Children[1].Content.Children
    if ($twrp[0].IsEnabled -or $twrp[1].IsEnabled) { throw 'Unverified EFS reset enabled' }
    Test-OfflineButton $twrp[3] 'Backup EFS' 'TWRP recovery'
    Test-OfflineButton $twrp[5] 'Restore EFS' 'TWRP recovery'
    $cit = $tools[4].ContextMenu.Items[0]
    if ($cit.Header -ne 'Hardware Test (CIT)') { throw 'Hardware test shortcut missing' }
    $log.Blocks.Clear()
    $cit.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    if (![Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text.Contains('authorized ADB device')) { throw 'Hardware test needs authorized ADB' }
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Qualcomm)
    foreach ($tool in 'Adb Toolkit','Fastboot Toolkit') {
        $type.GetField('_activeSubTab',$flags).SetValue($window,$tool)
        $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
        $workspace = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
        $ops = $type.GetField('_radioOps',$flags).GetValue($window)
        if ($tool -eq 'Adb Toolkit') {
            if ($ops.ContainsKey('fb_read') -or !$ops.ContainsKey('adb_reb_side')) { throw 'Wrong ADB actions' }
            Test-OfflineButton $workspace.Children[1] 'Start' 'No ADB device'
            $ops['adb_radio'].IsChecked = $true
            Test-OfflineButton $workspace.Children[1] 'Start' 'authorized ADB'
        } else {
            if ($ops.ContainsKey('adb_read') -or !$ops.ContainsKey('fb_reb_rec')) { throw 'Wrong Fastboot actions' }
            foreach ($key in 'fb_read','fb_parts','fb_slots') {
                $ops[$key].IsChecked = $true
                Test-OfflineButton $workspace.Children[1] 'Start' 'Fastboot device'
            }
        }
    }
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
    $mi.Children[0].Children[9].IsChecked = $true
    if ($mi.Children[2].Visibility -ne 'Visible') { throw 'ZIP picker missing for OTA inspection' }
    Test-OfflineButton $mi.Children[3] 'Start' 'Select an OTA ZIP'
    $mi.Children[0].Children[8].IsChecked = $true
    if ($mi.Children[2].Visibility -ne 'Collapsed') { throw 'ZIP picker visible for reboot' }
    $qcn = $type.GetMethod('BuildNestedQcnToolView',$flags).Invoke($window,@())
    $options = $qcn.Content.Children[0].Children
    if (($options[3].Items -join ',') -ne 'Default,SIM 1,SIM 2') { throw 'Unexpected QCN profile labels' }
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
    $adb = [OpenDFT.AdbDevice]::new()
    $adb.Serial = 'TEST'
    $type.GetField('_adbDevices',$flags).GetValue($window).Add($adb)
    $adbCombo = $type.GetField('_adbCombo',$flags).GetValue($window)
    $null = $adbCombo.Items.Add('TEST')
    $adbCombo.SelectedIndex = 0
    $canRun = $type.GetMethod('SupportsAdbAction',$flags)
    foreach ($state in 'device','recovery','sideload','offline','unauthorized') {
        $adb.State = $state
        if ($canRun.Invoke($window,@('adb_sideload_zip')) -ne ($state -eq 'sideload')) { throw "Bad sideload gate for $state" }
        if ($canRun.Invoke($window,@('adb_reboot_system')) -ne ($state -in 'device','recovery')) { throw "Bad reboot gate for $state" }
    }
    $adb.State = 'device'
    $type.GetField('_packageDevice',$flags).SetValue($window,'TEST')
    $cache = $type.GetField('_cachedPackages',$flags).GetValue($window)
    foreach ($name in 'org.user','org.system','org.disabled') {
        $item = [OpenDFT.PackageInfo]::new()
        $item.PackageName = $name
        $item.IsSystem = $name -eq 'org.system'
        $item.IsDisabled = $name -eq 'org.disabled'
        $cache.Add($item)
    }
    $filter = $type.GetField('_packageType',$flags).GetValue($window)
    foreach ($i in 1,2,3,0) {
        $filter.SelectedIndex = $i
        if ($list.Items.Count -ne @(3,2,1,1)[$i]) { throw "Wrong package filter $i" }
    }
    $type.GetField('_pkgFilterBox',$flags).GetValue($window).Text = 'disabled'
    if ($list.Items.Count -ne 1 -or $list.Items[0] -ne 'org.disabled [DISABLED]') { throw 'Package search mismatch' }
    Write-Output "Passed $count WPF layout checks, 14 offline button checks, Smart Test and CIT menus, mode gates, progress, target selection, EDL/MTK ports, Mi Assistant, QCN filters, EFS, APK filtering and multi-select."
} finally {
    $window.Close()
}
