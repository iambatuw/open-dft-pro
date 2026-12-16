# Run after build.ps1. The window is never shown, so Loaded cannot start device scans.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$exe = Join-Path $PSScriptRoot '..\release\OpenDFT.exe'
$null = [Reflection.Assembly]::LoadFrom((Resolve-Path $exe).Path)
$type = [OpenDFT.MainWindow]
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$script:pickPath = $null
$script:pickCount = 0
$script:pickedFilter = ''
$script:beforePick = $null
$picker = [Func[Microsoft.Win32.FileDialog,bool]] {
    param($dialog)
    $script:pickCount++
    $script:pickedFilter = $dialog.Filter
    if ($script:beforePick) { & $script:beforePick }
    if (!$script:pickPath) { return $false }
    $dialog.FileName = $script:pickPath
    return $true
}
$external = [Action[string,bool]] {
    param($target, $create)
    $script:lastExternal = $target
    $script:createExternalFolder = $create
}
$constructor = $type.GetConstructor($flags,$null,[type[]]@($picker.GetType(),$external.GetType()),$null)
$window = $constructor.Invoke(@($picker,$external))
$externalTargets = @{
    'Open Backups' = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'OpenDFT\Backups')
    'Open Drivers Folder' = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenDFT\Drivers')
    'Official Google USB Driver Page' = 'https://developer.android.com/studio/run/win-usb'
    'Open Device Manager (devmgmt.msc)' = (Join-Path ([Environment]::SystemDirectory) 'devmgmt.msc')
}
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
$routed = [Collections.Generic.HashSet[string]]::new()
$serviceChecks = 0
$busyChecks = 0
$directChecks = 0
$busyDirectChecks = 0
$assistantChecks = 0
$localButtons = @{}
$log = $type.GetField('_logBox',$flags).GetValue($window).Document
$busy = $type.GetField('_isBusy',$flags)
$startButtons = [Collections.Generic.List[object]]::new()
$visibleOps = [Collections.Generic.List[string]]::new()

. (Join-Path $PSScriptRoot 'WorkspaceControls.ps1')

try {
    Test-GuardedActions
    Test-ApplicationControls $window.Content.Children[0] 'Top menu'
    Test-ApplicationControls $window.Content.Children[1].Children[0] 'Connection panel'
    foreach ($tool in 'Apk Manager','Partition / Slot') {
        $event = if ($tool -eq 'Apk Manager') { [Windows.Controls.Button]::ClickEvent } else { [Windows.Controls.MenuItem]::ClickEvent }
        $localButtons[$tool].RaiseEvent([Windows.RoutedEventArgs]::new($event))
        if ($type.GetField('_activeNestedTab',$flags).GetValue($window) -ne $tool) { throw "Broken shortcut to $tool" }
        ($inventory | Where-Object { $_.View -eq 'Top menu' -and $_.Label -eq $tool }).Test = 'Navigation'
    }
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
    $unchecked = @($inventory | Where-Object Test -eq 'Handler only')
    if ($unchecked.Count) { throw "Unhandled test cases for buttons: $($unchecked.Label -join ', ')" }
    $edl = @($inventory | Where-Object View -eq 'Huawei / Service EDL')
    $unisoc = @($inventory | Where-Object View -eq 'Unisoc / DIAG Tools')
    if ('Scan Qualcomm EDL (9008)' -notin $edl.Label) { throw 'Missing Huawei EDL scanner' }
    if ('Scan Unisoc USB' -notin $unisoc.Label -or $unisoc.Label -like 'Enable Diag*') { throw 'Incorrect Unisoc tools' }
    $csvOptions = @{}
    if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions.NoTypeInformation = $true }
    Write-Output "Audited $views views, $($inventory.Count) control appearances, $($seen.Count) radio actions."
    Write-Output "Checked $directChecks direct no-device clicks, $busyChecks busy Start clicks and $serviceChecks no-device Start clicks across $($routed.Count) distinct actions."
    Write-Output "Checked $busyDirectChecks busy menu/button clicks, $assistantChecks recovery choices and $pickCount file dialog cancellations."
    function Invoke-NavigationTab($control) {
        $press = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Left)
        $press.RoutedEvent = [Windows.UIElement]::MouseLeftButtonDownEvent
        $control.RaiseEvent($press)
        if (!$press.Handled) { throw 'Tab has no active navigation handler' }
    }
    $brandButtons = $type.GetField('_brandTabBorders',$flags).GetValue($window)
    $subButtons = $type.GetField('_subTabStrip',$flags).GetValue($window)
    $tabChecks = 0
    foreach ($brand in [Enum]::GetValues([OpenDFT.BrandTab])) {
        Invoke-NavigationTab $brandButtons[$brand]
        $names = $tabs.Invoke($null,@($brand))
        if ($type.GetField('_activeBrand',$flags).GetValue($window) -ne $brand -or $subButtons.Children.Count -ne $names.Count) {
            throw "Brand tab navigation failed: $brand"
        }
        $tabChecks++
        for ($i=0; $i -lt $names.Count; $i++) {
            $sub = $subButtons.Children[$i]
            Invoke-NavigationTab $sub
            if ($sub.Child.Text -ne $names[$i] -or $type.GetField('_activeSubTab',$flags).GetValue($window) -ne $names[$i]) {
                throw "Subtab navigation failed: $brand / $($names[$i])"
            }
            $tabChecks++
        }
    }
    Write-Output "Passed $tabChecks brand and subtab navigation clicks."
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
    if (($options[3].Items -join ',') -ne 'Default,NV 1,NV 2') { throw 'Unexpected QCN profile labels' }
    if ($options[4].Content -ne 'Read by reference' -or !$options[4].IsChecked -or $options[6].Visibility -ne 'Collapsed') {
        throw 'Reference QCN should be the initial read mode'
    }
    $options[4].IsChecked = $false
    if ($options[5].Visibility -ne 'Visible' -or $options[6].Text -ne '8191') { throw 'Missing NV range controls' }
    Test-OfflineButton $qcn.Content.Children[1].Children[0] 'READ QCN' 'Diagnostics COM port'
    $options[4].IsChecked = $true
    if ($options[5].Visibility -ne 'Collapsed' -or $options[6].Visibility -ne 'Collapsed') { throw 'NV range controls still visible' }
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
    $zipBox = $type.GetField('_sideloadZipBox',$flags).GetValue($window)
    $zipBox.Text = 'local-ota.zip'
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne 1 -or $cache.Count -ne 3) { throw 'ADB reorder lost the selected device' }
    if ($zipBox.Text -ne 'local-ota.zip') { throw 'ADB reorder lost the current OTA file' }
    $scanning.SetValue($window,$true)
    try {
        $adbCombo.SelectedIndex = 0
        if ($cache.Count -or $list.Items.Count) { throw 'Manual ADB change during AUTO scan retained previous packages' }
        if ($zipBox.Text) { throw 'Manual ADB change during AUTO scan retained the previous OTA file' }
        $adbCombo.SelectedIndex = 1
    } finally { $scanning.SetValue($window,$false) }
    $zipBox.Text = 'local-ota.zip'
    $null = $type.GetMethod('BuildNestedPartitionsView',$flags).Invoke($window,@())
    $imageInput = $type.GetField('_flashFileBox',$flags).GetValue($window)
    $eraseList = $type.GetField('_erasePartCombo',$flags).GetValue($window)
    $imageInput.Text = 'device-specific.img'
    $eraseList.SelectedIndex = 2
    $adbSet = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
    $adbSet.Add($other)
    $fbSet = [Collections.Generic.List[OpenDFT.FastbootDevice]]::new()
    $replacement = [OpenDFT.FastbootDevice]::new()
    $replacement.Serial = 'REPLACEMENT'
    $fbSet.Add($replacement)
    Set-TestConnections
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne -1 -or $portList.SelectedIndex -ne -1 -or $cache.Count) { throw 'Silent target switch on rescan' }
    if ($zipBox.Text -or $imageInput.Text -or $eraseList.SelectedItem -eq 'userdata') { throw 'Stale firmware or erase selection after target disconnect' }
    $adbCombo.SelectedIndex = 0
    $portList.SelectedIndex = 0
    Set-TestConnections
    if ($adbCombo.SelectedIndex -ne 0 -or $portList.SelectedIndex -ne 0) { throw 'Explicit selection lost on rescan' }
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Xiaomi)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Fastboot')
    $type.GetField('_xiaomiFastbootNestedTab',$flags).SetValue($window,'Services')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $fbView = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $recovery = $fbView.Children[1].Children[0].Children[0].Content
    $script:pickPath = 'fixture.img'
    try {
        $script:beforePick = { $portList.SelectedIndex = -1; $portList.SelectedIndex = 0 }
        $browseRecovery = $recovery.Children[0].Children[0]
        $browseRecovery.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        if ($recovery.Children[1].IsEnabled) { throw 'A target change inside the picker was ignored' }
        $script:beforePick = $null
        $browseRecovery.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        if (!$recovery.Children[1].IsEnabled -or $recovery.Children[0].Children[1].Text -ne 'fixture.img') {
            throw 'Stable target rejected the selected recovery path'
        }
    } finally {
        $script:pickPath = $null
        $script:beforePick = $null
    }
    Set-TestConnections
    if (!$recovery.Children[1].IsEnabled) { throw 'Stable Fastboot scan removed the current recovery file' }
    $portList.SelectedIndex = -1
    if ($recovery.Children[1].IsEnabled -or $recovery.Children[0].Children[1].Text) { throw 'Fastboot change retained recovery image' }
    $portList.SelectedIndex = 0
    Invoke-NavigationTab $fbView.Children[0].Children[1]
    $fbView = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $flashPanel = $fbView.Children[1].Content
    $fake = [OpenDFT.FirmwarePartEntry]::new()
    $fake.PartitionName = 'recovery'
    $fake.FileName = 'recovery.img'
    $null = $flashPanel.Children[2].Items.Add($fake)
    $flashPanel.Children[2].SelectedIndex = 0
    if (!$flashPanel.Children[3].IsEnabled) { throw 'Fastboot image selection ignored' }
    $portList.SelectedIndex = -1
    if ($flashPanel.Children[3].IsEnabled -or $flashPanel.Children[2].SelectedIndex -ge 0) { throw 'File list selection retained across Fastboot devices' }
    $portList.SelectedIndex = 0
    Write-Output 'Passed OTA, partition, recovery and image target-change checks.'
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
    $first = $fields[2].Children[0].Child.Children[1]
    $second = $fields[3].Children[0].Child.Children[1]
    if ($first.IsEnabled -or $second.IsEnabled -or $card[0].IsEnabled) { throw 'Repair form initially active' }
    if ($first.ToolTip -ne 'IMEI (NV 1)' -or $second.ToolTip -ne 'IMEI (NV 2)' -or
        $fields[2].Children[1].ToolTip -ne $first.ToolTip -or $fields[3].Children[1].ToolTip -ne $second.ToolTip) {
        throw 'Repair form labels do not match indexed NV targets'
    }
    if ($first.MaxLength -le 15 -or $second.MaxLength -le 15) { throw 'An overlong paste could be truncated to 15 digits' }
    $diagInfo = [OpenDFT.DiagDeviceInfo]::new()
    $diagInfo.ComPort = 'TEST'
    $diagInfo.ModemModel = 'test.lab'
    $diagInfo.MsmVersion = '17'
    $diagInfo.LegacyImei = 'Empty'
    $diagInfo.Imei1 = 'Empty'
    $diagInfo.Imei2 = 'Bad parameter (NV status 6)'
    $diagInfo.WifiMac = '020304050607'
    $diagInfo.BtMac = '070605040302'
    $diagInfo.GetType().GetProperty('UnavailableFields').SetValue($diagInfo,1)
    $showDiag = $type.GetMethod('AppendDiagResult',$flags)
    $log.Blocks.Clear()
    $showDiag.Invoke($window,@($diagInfo,[TimeSpan]::FromSeconds(2)))
    $report = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
    if ($report -notmatch 'Modem model:\s*test\.lab' -or $report -notmatch 'MSM Version:\s*17') {
        throw 'Modem model label or MSM version is incorrect'
    }
    if (!$report.Contains('IMEI (Default)') -or !$report.Contains('IMEI (NV 1)') -or !$report.Contains('IMEI (NV 2)') -or
        !$report.Contains('NV status 6') -or !$report.Contains('[Partial] 1 of 5') -or $report.Contains('[Success]')) {
        throw 'Incomplete DIAG results either lack a reason or report success'
    }
    $diagInfo.Imei2 = 'Empty'
    $diagInfo.GetType().GetProperty('UnavailableFields').SetValue($diagInfo,0)
    $log.Blocks.Clear()
    $showDiag.Invoke($window,@($diagInfo,[TimeSpan]::FromSeconds(2)))
    $report = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
    if (!$report.Contains('[Success]') -or $report.Contains('[Partial]')) { throw 'Complete DIAG result not marked successful' }
    Write-Output 'Passed full and partial DIAG report checks with synthetic data.'
    $log.Blocks.Clear()
    $card[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if (![Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text.Contains('Repair blocked')) {
        throw 'Repair event accepted without consent'
    }
    foreach ($row in 2,3) {
        $fields[$row].Children[1].IsChecked = $true
        $fields[0].IsChecked = $true
        $inputBox = $fields[$row].Children[0].Child.Children[1]
        foreach ($invalid in '123','000000000000000','111111111111111','not-numeric','4901542032375189','490154203237518 ') {
            $inputBox.Text = $invalid
            if ($card[0].IsEnabled) { throw "Invalid entry permitted for row $row" }
        }
        $inputBox.Text = '490154203237518'
        if (!$card[0].IsEnabled) { throw "Valid synthetic input permanently blocked for row $row" }
        $fields[0].IsChecked = $false
        if ($card[0].IsEnabled) { throw 'Repair remained enabled after revoking consent' }
        $fields[0].IsChecked = $true
        $fields[$row].Children[1].IsChecked = $false
        $inputBox.Clear()
    }
    $fields[2].Children[1].IsChecked = $true
    $fields[3].Children[1].IsChecked = $true
    $first.Text = $second.Text = '490154203237518'
    if ($card[0].IsEnabled) { throw 'Duplicate input across both NV arrays was accepted' }
    $fields[2].Children[1].IsChecked = $false
    $fields[3].Children[1].IsChecked = $false
    $first.Clear()
    $second.Clear()
    Write-Output 'Passed blocked consent, duplicate and invalid-input checks for both fields.'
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
    if ($first.ToolTip -ne 'IMEI (Default)' -or $fields[2].Children[1].ToolTip -ne $first.ToolTip -or
        $fields[3].Children[1].IsEnabled -or $second.IsEnabled) { throw 'Default mode mislabels the target or enables a second record' }
    $fields[0].IsChecked = $true
    $entry.Text = '123'
    $scanning.SetValue($window,$true)
    try {
        $portList.SelectedIndex = -1
        if ($fields[0].IsChecked -or $entry.Text -or $entry.CanUndo) { throw 'Manual port change during AUTO scan retained prior input' }
    } finally { $scanning.SetValue($window,$false) }
    $stop = $type.GetField('_stopBtn',$flags).GetValue($window)
    $type.GetMethod('StartOperationRaw',$flags).Invoke($window,@('Stop test',$false))
    if ($adbCombo.IsEnabled -or $portList.IsEnabled -or !$stop.IsEnabled) { throw 'Device selection not locked during an operation' }
    $stop.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($stop.IsEnabled) { throw 'Stop button stayed enabled while stopping' }
    $type.GetMethod('EndOperation',$flags).Invoke($window,@($false))
    if (!$adbCombo.IsEnabled -or !$portList.IsEnabled -or $progress.Text -ne 'Stopped') { throw 'Stop did not release both target selectors' }
    $diagTarget = $type.GetMethod('SelectedDiagPort',$flags)
    $otherUsb.Name = 'Diagnostics'
    $otherUsb.ChipHint = 'Qualcomm'
    $portList.SelectedIndex = 0
    if ($null -eq $diagTarget.Invoke($window,@())) { throw 'Unique fixture port unexpectedly unavailable' }
    if ($script:pickPath -or $script:beforePick) { throw 'Reference file cancellation test requires an empty picker' }
    $picksBefore = $script:pickCount
    $qcn.Content.Children[1].Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($script:pickCount -ne ($picksBefore + 1) -or !$script:pickedFilter.Contains('*.xqcn') -or
        $busy.GetValue($window) -or !$portList.IsEnabled) { throw 'Cancelled QCN reference picker started an operation' }
    $priorVersion = $type.GetField('_portSelectionVersion',$flags).GetValue($window)
    $clash = [OpenDFT.ComPortInfo]::new()
    $clash.Name = 'Other device'
    $clash.ComPort = $otherUsb.ComPort.ToLowerInvariant()
    $clash.PnpDeviceId = 'USB\C'
    $portsBeforeCollision = $usbSet
    $usbSet = [Collections.Generic.List[OpenDFT.ComPortInfo]]::new()
    $usbSet.Add($otherUsb)
    $usbSet.Add($clash)
    Set-TestConnections
    if ($portList.SelectedIndex -ne -1) { throw 'Conflicting COM number retained a target during rescan' }
    $portList.SelectedIndex = 0
    if ($null -ne $diagTarget.Invoke($window,@())) { throw 'Manual selection accepted an ambiguous COM port' }
    $usbSet = $portsBeforeCollision
    Set-TestConnections
    $portList.SelectedIndex = 0
    if ($type.GetMethod('SelectionMatches',$flags).Invoke($window,@($otherUsb,$priorVersion))) {
        throw 'Reconnecting a device must not reuse a previous confirmation'
    }
    Write-Output 'Passed duplicate COM and stale confirmation checks.'
    $adbSet.Add($other)
    $fbSet.Add($replacement)
    $fbSet.Add($replacement)
    Set-TestConnections
    $adbCombo.SelectedIndex = 0
    $portList.SelectedIndex = 0
    if ($type.GetMethod('SelectedAdbSerial',$flags).Invoke($window,@()) -or $selected.Invoke($window,@())) {
        throw 'Ambiguous serial was allowed as a command target'
    }
    . (Join-Path $PSScriptRoot 'PlatformToolSmoke.ps1')
    $inventory | Export-Csv -Path (Join-Path $PSScriptRoot '..\release\OpenDFT-feature-audit.csv') -Encoding UTF8 @csvOptions
    Write-Output "Passed $count WPF layout checks, $offlineChecks offline button checks, Smart Test and CIT menus, mode gates, progress, target selection, EDL/MTK ports, Mi Assistant, QCN filters, EFS, APK filtering and multi-select."
} finally {
    $window.Close()
}
