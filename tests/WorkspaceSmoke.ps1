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
$views = 0
$inventory = [Collections.Generic.List[object]]::new()
$events = [Windows.UIElement].GetProperty('EventHandlersStore',$flags)
$dispatch = Get-Content (Join-Path $PSScriptRoot '..\src\MainWindow.cs') -Raw
$dispatch = $dispatch.Substring($dispatch.IndexOf('private async Task ExecuteSelectedRadioOpAsync()'))
$dispatch = $dispatch.Substring(0,$dispatch.IndexOf('private static Border CreateReadonlyRowBox'))
$handlers = [regex]::Matches($dispatch,'case "([a-z0-9_]+)":') | ForEach-Object { $_.Groups[1].Value }
$seen = [Collections.Generic.HashSet[string]]::new()

# Read the application's logical controls and click handlers without invoking them.
function Test-ApplicationControls($element, [string]$view) {
    if ($element -isnot [Windows.DependencyObject]) { return }
    if ($element -is [Windows.Controls.Button] -or $element -is [Windows.Controls.MenuItem]) {
        $menu = $element -is [Windows.Controls.MenuItem]
        $event = if ($menu) { [Windows.Controls.MenuItem]::ClickEvent } else { [Windows.Controls.Button]::ClickEvent }
        $name = [Windows.Automation.AutomationProperties]::GetName($element)
        if (!$name) { $name = if ($menu) { $element.Header } else { $element.Content } }
        if ($name -is [Windows.Controls.Panel]) {
            $name = ($name.Children | Where-Object { $_ -is [Windows.Controls.TextBlock] } | ForEach-Object { $_.Text }) -join ' '
        }
        if (!$name) { throw "Unnamed control in $view" }
        $store = $events.GetValue($element)
        $wired = $null -ne $store -and $store.GetRoutedEventHandlers($event).Length -gt 0
        if (!$wired -and ($element.IsEnabled -or $name -notin 'Wipe EFS','Wipe EFS(adb) New')) {
            throw "No Click handler for $view / $name"
        }
        $inventory.Add([pscustomobject]@{ View=$view; Control=if ($menu) {'Menu'} else {'Button'}; Label=$name; State=if ($wired) {'Wired'} else {'Unavailable'} })
    }
    if ($element -is [Windows.FrameworkElement] -and $element.ReadLocalValue([Windows.FrameworkElement]::ContextMenuProperty) -is [Windows.Controls.ContextMenu]) {
        Test-ApplicationControls $element.ContextMenu $view
    }
    if ($element -is [Windows.Controls.RadioButton]) {
        $key = $null
        if ($element.GroupName -eq 'ServiceOp') {
            $ops = $type.GetField('_radioOps',$flags).GetValue($window)
            foreach ($kv in $ops.GetEnumerator()) { if ($kv.Value -eq $element) { $key = $kv.Key; break } }
            if (!$key -or $key -notin $handlers) { throw "Missing radio dispatch in $view for $($element.Content)" }
            $null = $seen.Add($key)
        }
        $inventory.Add([pscustomobject]@{ View=$view; Control='Radio'; Label=$element.Content; State=if ($key) { $key } else { 'Choice' } })
    }
    foreach ($child in [Windows.LogicalTreeHelper]::GetChildren($element)) {
        if ($child -is [Windows.DependencyObject]) { Test-ApplicationControls $child $view }
    }
}

function Test-WorkspaceLayout([string]$name, [bool]$render = $true) {
    if ($render) { $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@()) }
    $viewer = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child
    Test-ApplicationControls $viewer.Content $name
    $script:views++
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
    Test-ApplicationControls $window.Content.Children[0] 'Top menu'
    Test-ApplicationControls $window.Content.Children[1].Children[0] 'Connection panel'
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
            } elseif (($brand -eq 'Huawei' -and $name -ne 'Service EDL') -or ($brand -eq 'Xiaomi' -and $name -eq 'MediaTek')) {
                $field = if ($brand -eq 'Huawei') { '_huaweiNestedTab' } else { '_mtkNestedTab' }
                foreach ($nested in 'Services','Flash') {
                    $type.GetField($field,$flags).SetValue($window,$nested)
                    Test-WorkspaceLayout "$brand / $name / $nested"
                }
            } elseif ($name -in 'ADB / Fastboot','Fastboot / ADB') {
                foreach ($fastbootMode in $false,$true) {
                    $type.GetMethod('RenderTransportToolkit',$flags).Invoke($window,@($fastbootMode,$true))
                    $mode = if ($fastbootMode) { 'Fastboot' } else { 'ADB' }
                    Test-WorkspaceLayout "$brand / $name / $mode" $false
                }
            } else {
                Test-WorkspaceLayout "$brand / $name"
                if ($brand -eq 'MediaTek' -and $name -eq 'Services') {
                    $workspace = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
                    $row = $workspace.Children[0].Content.Children[1]
                    $search = $row.Children[1]
                    $models = $row.Children[2]
                    $ops = $type.GetField('_radioOps',$flags).GetValue($window)
                    $search.Text = '14c'
                    if ($models.SelectedItem.Codename -ne 'lake' -or !$ops['adb_dis_upd'].IsEnabled) { throw 'MediaTek model search failed' }
                    $ops['adb_dis_upd'].IsChecked = $true
                    $search.Text = 'SM-A155F'
                    if ($models.SelectedItem.Brand -ne 'Samsung' -or $ops['adb_dis_upd'].IsEnabled -or
                        $ops['adb_en_upd'].IsEnabled -or !$ops['adb_read'].IsChecked) { throw 'Xiaomi action retained after changing brands' }
                    $search.Text = 'no_match_999'
                    if ($models.IsEnabled -or $ops['adb_dis_upd'].IsEnabled) { throw 'Empty model selection retained' }
                    $search.Clear()
                    if ($models.SelectedItem.DisplayText -ne 'Auto') { throw 'MediaTek search reset failed' }
                }
            }
        }
    }
    $unused = $handlers | Where-Object { !$seen.Contains($_) }
    if ($unused) { throw "No UI path to radio operations: $unused" }
    $edl = @($inventory | Where-Object View -eq 'Huawei / Service EDL')
    $unisoc = @($inventory | Where-Object View -eq 'Unisoc / DIAG Tools')
    if ('Scan Qualcomm EDL (9008)' -notin $edl.Label) { throw 'Missing Huawei EDL scanner' }
    if ('Scan Unisoc USB' -notin $unisoc.Label -or $unisoc.Label -like 'Enable Diag*') { throw 'Incorrect Unisoc tools' }
    $csvOptions = @{}
    if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions.NoTypeInformation = $true }
    $inventory | Export-Csv -Path (Join-Path $PSScriptRoot '..\release\OpenDFT-feature-audit.csv') -Encoding UTF8 @csvOptions
    Write-Output "Audited $views views, $($inventory.Count) control appearances, $($seen.Count) radio actions."
    # Exercise only actions that exit locally when both device collections are empty.
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Xiaomi)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Xiaomi Special')
    $type.GetField('_activeNestedTab',$flags).SetValue($window,'QCN Tool')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $view = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $right = $view.Children[0].Children[1].Children
    $tools = $right[1].Content.Children
    $actions = $view.Children[1].Children[1].Child.Content.Children[1].Children
    $log = $type.GetField('_logBox',$flags).GetValue($window).Document
    $offlineChecks = 0
    function Test-OfflineButton($button, $label, $expected) {
        if ([System.Windows.Automation.AutomationProperties]::GetName($button) -ne $label) { throw "Unexpected button at $label" }
        $log.Blocks.Clear()
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
        if (!$message.Contains($expected)) { throw "Unexpected offline behavior for $label" }
        $script:offlineChecks++
    }
    function Test-OperationMode($group, $diagFirst) {
        if ($group.Header.Text -ne 'Operation Mode') { throw 'Operation Mode missing' }
        $choices = $group.Content.Children[0].Children
        $read = $group.Content.Children[1]
        if ($choices.Count -ne 2 -or $choices[0].Content -ne 'ADB' -or $choices[1].Content -ne 'DIAG' -or
            $choices[1].IsChecked -ne $diagFirst -or $choices[0].IsChecked -eq $diagFirst) { throw 'Wrong read mode' }
        $choices[0].IsChecked = $true
        Test-OfflineButton $read 'Read Info' 'No ADB device'
        $choices[1].IsChecked = $true
        if ($choices[0].IsChecked) { throw 'Read modes must be exclusive' }
        Test-OfflineButton $read 'Read Info' 'Scan PORT'
    }
    Test-OperationMode $right[0] $false
    Test-OfflineButton $tools[0] 'Enable Diag' 'authorized ADB device'
    if ($tools[0].ContextMenu.Items[0].Header -ne 'Smart Test Config') { throw 'Direct Smart Test entry missing' }
    Test-OfflineButton $actions[0] 'READ QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[2] 'WRITE QCN' 'Diagnostics COM port'
    Test-OfflineButton $actions[3] 'Compare with phone' 'Diagnostics COM port'
    $twrp = $right[2].Content.Children
    if ($twrp[0].IsEnabled -or $twrp[1].IsEnabled) { throw 'Unverified EFS reset enabled' }
    Test-OfflineButton $twrp[3] 'Backup EFS' 'TWRP recovery'
    Test-OfflineButton $twrp[5] 'Restore EFS' 'TWRP recovery'
    $cit = $tools[2].ContextMenu.Items[0]
    if ($cit.Header -ne 'Hardware Test (CIT)') { throw 'Hardware test shortcut missing' }
    $log.Blocks.Clear()
    $cit.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    if (![Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text.Contains('authorized ADB device')) { throw 'Hardware test needs authorized ADB' }
    foreach ($brand in 'Xiaomi','MediaTek') {
        $sub = if ($brand -eq 'Xiaomi') { 'MediaTek' } else { 'Services' }
        $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]$brand)
        $type.GetField('_activeSubTab',$flags).SetValue($window,$sub)
        $type.GetField('_mtkNestedTab',$flags).SetValue($window,'Services')
        $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
        $groups = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content.Children
        $ops = $type.GetField('_radioOps',$flags).GetValue($window)
        if ($ops['nvram_restore'].Content -ne 'Restore NVRAM (TWRP)' -or $ops['nvram_restore'].IsChecked) {
            throw "Missing or preselected NVRAM restore in $brand"
        }
        $ops['nvram_restore'].IsChecked = $true
        Test-OfflineButton $groups[$groups.Count-2].Content.Children[1] 'Start' 'TWRP recovery'
        if ($ops['nvdata_verify'].Content -ne 'Verify NVDATA Backup') { throw "Missing NVDATA verification in $brand" }
        foreach ($action in 'backup','restore') {
            $choice = $ops["nvdata_$action"]
            if (!$choice -or $choice.IsChecked -or $choice.Content -ne "$action NVDATA (TWRP)") {
                throw "Missing or preselected NVDATA $action in $brand"
            }
            $choice.IsChecked = $true
            if ($ops['nvram_restore'].IsChecked) { throw 'NVDATA selection retained NVRAM restore' }
            Test-OfflineButton $groups[$groups.Count-2].Content.Children[1] 'Start' 'TWRP recovery'
        }
        foreach ($action in 'backup','restore','verify') {
            $choice = $ops["nvpair_$action"]
            if (!$choice -or $choice.IsChecked -or $choice.Content -ne "$action NVRAM + NVDATA") {
                throw "Missing or preselected combined $action in $brand"
            }
            $choice.IsChecked = $true
            if ($ops['nvdata_restore'].IsChecked -or $ops['nvram_restore'].IsChecked) { throw 'Combined choice retained single restore' }
            if ($action -ne 'verify') {
                Test-OfflineButton $groups[$groups.Count-2].Content.Children[1] 'Start' 'TWRP recovery'
            }
        }
    }
    foreach ($brand in 'Xiaomi','GooglePixel') {
        $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]$brand)
        $type.GetField('_activeSubTab',$flags).SetValue($window,'Root / Boot')
        $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
        $groups = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content.Children
        if ($groups.Count -ne 3 -or $groups[0].Header.Text -ne 'Root Access [ADB]' -or
            $groups[1].Header.Text -ne 'Bootloader' -or $groups[2].Header.Text -ne 'Temporary Boot [Fastboot]') {
            throw "Root and temporary boot controls are mixed on $brand"
        }
        Test-OfflineButton $groups[0].Content.Children[0] 'Check Root' 'authorized ADB'
        Test-OfflineButton $groups[0].Content.Children[1] 'Verify After Reboot' 'authorized ADB'
        Test-OfflineButton $groups[1].Content.Children[0] 'OEM Unlock Check' 'authorized ADB'
        Test-OfflineButton $groups[1].Content.Children[1] 'Developer Options' 'authorized ADB'
        Test-OfflineButton $groups[1].Content.Children[2] 'Check Layout [ADB]' 'authorized ADB'
        Test-OfflineButton $groups[1].Content.Children[3] 'Check Fastboot' 'Fastboot device'
        $temp = $groups[2].Content.Children[1]
        if ($temp.IsEnabled -or [Windows.Automation.AutomationProperties]::GetName($temp) -ne 'Temp Boot (RAM)') {
            throw 'Temp Boot missing or enabled without an image'
        }
    }
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Qualcomm)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Diag & QCN')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    Test-OperationMode $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content.Children[0] $true
    foreach ($tool in 'General','Adb Toolkit','Fastboot Toolkit') {
        $type.GetField('_activeSubTab',$flags).SetValue($window,$tool)
        $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
        $workspace = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
        $start = if ($tool -eq 'General') { $workspace.Children[2] } else { $workspace.Children[1] }
        $ops = $type.GetField('_radioOps',$flags).GetValue($window)
        if ($tool -ne 'Fastboot Toolkit') {
            foreach ($key in 'efs_backup','efs_restore','efs_verify','adb_dis_upd','adb_en_upd') {
                if (!$ops.ContainsKey($key)) { throw "Missing $key in $tool" }
            }
            foreach ($key in 'efs_backup','efs_restore','adb_dis_upd','adb_en_upd') {
                $ops[$key].IsChecked = $true
                $expected = if ($key.StartsWith('efs_')) { 'TWRP recovery' } else { 'authorized ADB' }
                Test-OfflineButton $start 'Start' $expected
            }
        }
        if ($tool -eq 'General') {
            Test-OperationMode $workspace.Children[0] $true
            $ops['diag_menu'].IsChecked = $true
            Test-OfflineButton $start 'Start' 'authorized ADB'
            $ops['adb_props'].IsChecked = $true
            Test-OfflineButton $start 'Start' 'authorized ADB'
        } elseif ($tool -eq 'Adb Toolkit') {
            if ($ops.ContainsKey('fb_read') -or !$ops.ContainsKey('adb_reb_side')) { throw 'Wrong ADB actions' }
            $checks = $workspace.Children[2].Content.Children
            Test-OfflineButton $checks[0] 'OEM Unlock Check' 'authorized ADB'
            Test-OfflineButton $checks[1] 'Check Boot Layout' 'authorized ADB'
            Test-OfflineButton $checks[2] 'Check Root' 'authorized ADB'
            Test-OfflineButton $checks[3] 'Verify After Reboot' 'authorized ADB'
            $ops['adb_dev_settings'].IsChecked = $true
            Test-OfflineButton $start 'Start' 'authorized ADB'
            $ops['adb_read'].IsChecked = $true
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
    # Reproduce AUTO refreshes without scanning the host or launching ADB.
    $apply = $type.GetMethod('ApplyDeviceLists',$flags)
    $scanning = $type.GetField('_isScanning',$flags)
    $adbSet = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
    $fbSet = [Collections.Generic.List[OpenDFT.FastbootDevice]]::new()
    $usbSet = [Collections.Generic.List[OpenDFT.ComPortInfo]]::new()
    function Set-TestConnections {
        $scanning.SetValue($window,$true)
        try { $apply.Invoke($window,@($adbSet,$fbSet,$usbSet)) }
        finally { $scanning.SetValue($window,$false) }
    }
    $adb.TransportId = '1'
    $other = [OpenDFT.AdbDevice]::new()
    $other.Serial = 'OTHER'
    $other.State = 'device'
    $adbSet.Add($other)
    $adbSet.Add($adb)
    $fbSet.Add($fastboot)
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne 1 -or $cache.Count -ne 3) { throw 'ADB reorder lost the selected device' }
    $adbSet = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
    $adbSet.Add($other)
    $fbSet = [Collections.Generic.List[OpenDFT.FastbootDevice]]::new()
    $replacement = [OpenDFT.FastbootDevice]::new()
    $replacement.Serial = 'REPLACEMENT'
    $fbSet.Add($replacement)
    Set-TestConnections
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne -1 -or $portList.SelectedIndex -ne -1 -or $cache.Count) { throw 'Silent target switch on rescan' }
    $adbCombo.SelectedIndex = 0
    $portList.SelectedIndex = 0
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne 0 -or $portList.SelectedIndex -ne 0) { throw 'Explicit selection lost on rescan' }
    $otherAgain = [OpenDFT.AdbDevice]::new()
    $otherAgain.Serial = $other.Serial
    $otherAgain.TransportId = '2'
    $adbSet = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
    $adbSet.Add($otherAgain)
    $usb = [OpenDFT.ComPortInfo]::new()
    $usb.ComPort = 'COM7'
    $usb.Name = 'Test USB'
    $usb.PnpDeviceId = 'USB\A'
    $usbSet.Add($usb)
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne -1) { throw 'New transport reused ADB selection' }
    $portList.SelectedIndex = 1
    $fbSet = [Collections.Generic.List[OpenDFT.FastbootDevice]]::new()
    Set-TestConnections
    if ($portList.SelectedIndex -ne 0) { throw 'COM target lost on port list reorder' }
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Xiaomi)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Xiaomi Special')
    $type.GetField('_activeNestedTab',$flags).SetValue($window,'Security Tools')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $view = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $card = $view.Children[0].Children[0].Child.Children
    $fields = $card[2].Children
    $fields[0].IsChecked = $true
    $entry = $fields[2].Children[0].Child.Children[1]
    $entry.Text = '123'
    Set-TestConnections
    if ($entry.Text -ne '123' -or !$fields[0].IsChecked) { throw 'Stable scan cleared the form' }
    $otherUsb = [OpenDFT.ComPortInfo]::new()
    $otherUsb.ComPort = $usb.ComPort
    $otherUsb.Name = $usb.Name
    $otherUsb.PnpDeviceId = 'USB\B'
    $usbSet = [Collections.Generic.List[OpenDFT.ComPortInfo]]::new()
    $usbSet.Add($otherUsb)
    Set-TestConnections
    Set-TestConnections
    if ($portList.SelectedIndex -ne -1) { throw 'COM label reuse selected different hardware' }
    if ($fields[0].IsChecked -or $entry.Text -or $entry.CanUndo -or $card[0].IsEnabled) {
        throw 'Previous target input or confirmation retained on disconnect'
    }
    $portList.SelectedIndex = 0
    $fields[0].IsChecked = $true
    $entry.Text = '123'
    $fields[1].SelectedIndex = 1
    if ($fields[0].IsChecked -or $entry.Text -or $entry.CanUndo) { throw 'Mode change retained prior input' }
    $fields[0].IsChecked = $true
    $entry.Text = '123'
    $portList.SelectedIndex = -1
    if ($fields[0].IsChecked -or $entry.Text -or $entry.CanUndo) { throw 'Manual selection retained prior input' }
    $adbSet.Add($other)
    $fbSet.Add($replacement)
    $fbSet.Add($replacement)
    Set-TestConnections
    $adbCombo.SelectedIndex = 0
    $portList.SelectedIndex = 0
    if ($type.GetMethod('SelectedAdbSerial',$flags).Invoke($window,@()) -or $selected.Invoke($window,@())) {
        throw 'Ambiguous serial was allowed as a command target'
    }
    Write-Output "Passed $count WPF layout checks, $offlineChecks offline button checks, Smart Test and CIT menus, mode gates, progress, target selection, EDL/MTK ports, Mi Assistant, QCN filters, EFS, APK filtering and multi-select."
} finally {
    $window.Close()
}
