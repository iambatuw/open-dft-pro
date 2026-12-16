# Loaded by WorkspaceSmoke.ps1 after constructing the offline window.
function Test-GuardedActions {
    $guard = Get-Content (Join-Path $PSScriptRoot '..\src\SafetyGuard.cs') -Raw -Encoding UTF8
    $ui = @('MainWindow.cs','TransportToolkits.cs') | ForEach-Object {
        Get-Content (Join-Path $PSScriptRoot "..\src\$_") -Raw -Encoding UTF8
    }
    $actions = [regex]::Matches($guard,'case "((?:adb|fastboot)_[a-z0-9_]+)"') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    $calls = [regex]::Matches(($ui -join "$([Environment]::NewLine)"),'(?:RunGuarded(?:Adb|Fastboot)Action\(|ActionId\s*=\s*)"((?:adb|fastboot)_[a-z0-9_]+)"') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
    $diff = Compare-Object $actions $calls
    if (!$actions.Count -or $diff) { throw "Unmatched UI or SafetyGuard action: $($diff.InputObject)" }
    $fileActions = 'adb_install_apk','adb_sideload_zip','fastboot_flash_partition','fastboot_boot_image'
    foreach ($id in $actions) {
        $adbMode = $id.StartsWith('adb_')
        $request = [OpenDFT.SafeActionRequest]::new()
        $request.ActionId = $id
        $request.Mode = if ($adbMode) { 'Fastboot' } else { 'Adb' }
        $request.Serial = 'TEST-DEVICE'
        $request.PackageName = 'org.example'
        $request.Partition = 'cache'
        $request.TargetSlot = 'b'
        $wrong = [OpenDFT.SafetyGuard]::EvaluateActionSafety($request)
        if (!$wrong.Blocked -or $wrong.Args.Count) { throw "Wrong transport accepted by $id" }
        $request.Mode = if ($adbMode) { 'Adb' } else { 'Fastboot' }
        $request.Serial = ''
        $empty = [OpenDFT.SafetyGuard]::EvaluateActionSafety($request)
        if (!$empty.Blocked -or $empty.Args.Count) { throw "Missing serial accepted by $id" }
        $request.Serial = 'TEST-DEVICE'
        $preview = [OpenDFT.SafetyGuard]::EvaluateActionSafety($request)
        if ($preview.Blocked -ne ($id -in $fileActions) -or $preview.Args[0] -ne '-s' -or $preview.Args[1] -ne $request.Serial) {
            throw "Wrong target or missing input check in $id"
        }
        if (!$preview.Blocked -and (!$preview.Warning -or !$preview.DisplayCommand.StartsWith($preview.Executable + ' -s TEST-DEVICE '))) {
            throw "Incomplete confirmation for $id"
        }
    }
    Write-Output "Passed preview, missing serial and incompatible transport checks for $($actions.Count) guarded actions."
}

function Test-ExternalTarget($element,$event,[string]$name) {
    $script:lastExternal = $null
    $element.RaiseEvent([Windows.RoutedEventArgs]::new($event))
    if ($script:lastExternal -ne $externalTargets[$name] -or
        $script:createExternalFolder -ne ($name -in 'Open Backups','Open Drivers Folder')) {
        throw "Wrong external destination for $name"
    }
}

function Test-DirectControl($element,$event,[string]$view,[string]$name) {
    if (!$element.IsEnabled) { return 'Disabled' }
    if ($externalTargets.ContainsKey($name)) {
        Test-ExternalTarget $element $event $name
        return 'Destination only'
    }
    if ($name -in 'Root / Boot','Fastboot Flash','Apk Manager','Partition / Slot','Save Log','Changelog','Screenshot') {
        $localButtons[$name] = $element
    }
    $extension = switch -Regex ($name) {
        '^(Inspect QCN / XQCN|Export EFS from QCN)$' { '*.qcn'; break }
        '^Open rawprogram XML$' { '*.xml'; break }
        '^Inspect MTK Scatter |^Save Log' { '*.txt'; break }
        '^Browse \.zip$' { '*.zip'; break }
        '^Browse|^\.\.\.$' { '*.img'; break }
        '^Inspect PAC' { '*.pac'; break }
        '^Inspect TAR' { '*.tar'; break }
        '^Install Driver \(' { '*.inf'; break }
    }
    if ($extension) {
        $before = $script:pickCount
        $element.RaiseEvent([Windows.RoutedEventArgs]::new($event))
        if ($script:pickCount -ne ($before + 1) -or !$script:pickedFilter.Contains($extension) -or $busy.GetValue($window)) {
            throw "Unexpected file dialog or operation after Cancel in $view / $name"
        }
        return 'Picker cancel'
    }
    if ($name -match '^Scan (ADB|PORT|Windows COM Ports|MediaTek USB|Qualcomm EDL|Unisoc USB|USB / Missing Drivers)|^Google USB Driver|^Install Local SDK') {
        $busy.SetValue($window,$true)
        $log.Blocks.Clear()
        try { $element.RaiseEvent([Windows.RoutedEventArgs]::new($event)) }
        finally { $busy.SetValue($window,$false) }
        $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
        if (!$message.Contains('Wait for the current operation')) { throw "Busy check missing in $view / $name" }
        $script:busyDirectChecks++
        return 'Busy'
    }
    if ($name -in 'Changelog','Clear Log','DIAG Codes','Show Dial DIAG Codes') {
        $element.RaiseEvent([Windows.RoutedEventArgs]::new($event))
        $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
        if ($name -eq 'Clear Log') {
            if ($message.Trim()) { throw 'Clear Log did not clear the log' }
        } elseif (!$message.Contains($(if ($name -eq 'Changelog') { 'Changelog' } else { 'Dial DIAG PORT Code' }))) {
            throw "Missing help content for $name"
        }
        return 'Log'
    }
    if ($name -match '^(Reboot Options|Enable Diag\(No Root\)|Install Drivers|Settings)') {
        $expectedCount = if ($name -match '^Settings') { 4 } elseif ($name -match '^Enable Diag') { 6 } else { 7 }
        if (!$element.ContextMenu -or $element.ContextMenu.Items.Count -ne $expectedCount) {
            throw "Incomplete context menu in $view / $name"
        }
        return 'Menu contents'
    }
    $expected = switch -Regex ($name) {
        '^Read Info$' { if ($view -like 'Xiaomi / Fastboot /*') { 'Fastboot device' } else { 'No ADB device' } break }
        '^(Reboot System from Fastboot|Fastboot reboot|Reboot bootloader|Reboot recovery|Reboot fastbootd|Erase.*|Factory reset.*|Set Active slot [AB]|Slot -> [AB]|Flash \.img|Check Fastboot|Temp Boot \(RAM\))$' { 'Fastboot device'; break }
        '^Reboot .*\(ADB\)$|^Reboot EDL \[adb\]$|^Open (Samsung |\*)|^Enable Diag ?\((Root|new)\)$|^Read Samsung CSC|^List Packages$|^Scan Partitions' { 'No ADB device'; break }
        '^(Backup EFS|Restore EFS)$' { 'TWRP recovery'; break }
        '^(READ QCN|WRITE QCN|Compare with phone)$' { 'Diagnostics COM port'; break }
        '^(Enable Diag|Auto \(MIUI / HyperOS\)|Check Network|Backup Device Props|Developer Options|Check Boot Layout|Check Fastboot Layout|Check Layout \[ADB\]|Check Root|Verify After Reboot|OEM Unlock Check|Bootloader & AVB|Disable Update\(adb\)|Enable Update\(adb\)|Foreground App|Install APK|Screenshot|Hardware Test \(.+\)|Read Baseband & Parsed Telephony|Smart Test Config|Install local MiDiag APK\.\.\.)$' { 'authorized ADB'; break }
    }
    if (!$expected) { return 'Handler only' }
    $log.Blocks.Clear()
    $element.RaiseEvent([Windows.RoutedEventArgs]::new($event))
    $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
    if (!$message.Contains($expected) -or $busy.GetValue($window)) { throw "Wrong route in $view / $name ($expected): $message" }
    $script:directChecks++
    return 'No device'
}

# Only Test-DirectControl's allowlist may raise a click during inventory.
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
        if (!$menu -and $name -eq 'Start') { $startButtons.Add($element) }
        $store = $events.GetValue($element)
        $wired = $null -ne $store -and $store.GetRoutedEventHandlers($event).Length -gt 0
        if (!$wired -and ($element.IsEnabled -or $name -notin 'Wipe EFS','Wipe EFS(adb) New')) {
            throw "No Click handler for $view / $name"
        }
        $check = Test-DirectControl $element $event $view $name
        $inventory.Add([pscustomobject]@{ View=$view; Control=if ($menu) {'Menu'} else {'Button'}; Label=$name; State=if ($wired) {'Wired'} else {'Unavailable'}; Test=$check })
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
            $visibleOps.Add($key)
        }
        $coverage = if (!$key) { 'Choice' } elseif (!$element.IsEnabled) { 'Disabled' }
            elseif ($key -like '*_verify' -or $key -eq 'qcn_inspect') { 'Busy + picker cancel' }
            elseif ($key -eq 'open_backups') { 'Busy + destination' }
            elseif ($key -eq 'ports_scan') { 'Busy' }
            else { 'Busy + no device' }
        $inventory.Add([pscustomobject]@{ View=$view; Control='Radio'; Label=$element.Content; State=if ($key) { $key } else { 'Choice' }; Test=$coverage })
    }
    foreach ($child in [Windows.LogicalTreeHelper]::GetChildren($element)) {
        if ($child -is [Windows.DependencyObject]) { Test-ApplicationControls $child $view }
    }
}

function Test-ServiceButtons([string]$view) {
    if (!$visibleOps.Count) { return }
    if ($startButtons.Count -ne 1) { throw "Expected exactly one Start button in $view" }
    $button = $startButtons[0]
    $ops = $type.GetField('_radioOps',$flags).GetValue($window)
    $prior = @($visibleOps | Where-Object { $ops[$_].IsChecked })
    if ($prior.Count -ne 1 -or !$ops[$prior[0]].IsEnabled) { throw "Invalid initial service in $view" }
    try {
        foreach ($key in $visibleOps) {
            if (!$ops[$key].IsEnabled) { continue }
            $ops[$key].IsChecked = $true
            if (@($visibleOps | Where-Object { $ops[$_].IsChecked }).Count -ne 1) { throw "Ambiguous service selection in $view / $key" }
            $busy.SetValue($window,$true)
            $log.Blocks.Clear()
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            $busy.SetValue($window,$false)
            $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
            if (!$message.Contains('Wait for the current operation')) { throw "Start ignored busy state in $view / $key" }
            $script:busyChecks++
            if ($key -like '*_verify' -or $key -eq 'qcn_inspect') {
                $before = $script:pickCount
                $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
                $ext = if ($key -eq 'qcn_inspect') { '*.qcn' } else { '*.ab' }
                if ($script:pickCount -ne ($before + 1) -or !$script:pickedFilter.Contains($ext) -or $busy.GetValue($window)) {
                    throw "Start did not handle file dialog cancellation for $key"
                }
                continue
            }
            if ($key -eq 'open_backups') {
                Test-ExternalTarget $button ([Windows.Controls.Button]::ClickEvent) 'Open Backups'
                continue
            }
            if ($key -eq 'ports_scan') { continue }
            $expected = if ($key.StartsWith('fb_')) { 'Fastboot device' }
                elseif ($key -match '^(efs|nvram|nvdata|nvpair)_') { 'TWRP recovery' }
                elseif ($key -match '^adb_reb_|^adb_(read|parts|wifi)$|^hw_diag$') { 'No ADB device' }
                else { 'authorized ADB' }
            $log.Blocks.Clear()
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
            if (!$message.Contains($expected) -or $busy.GetValue($window)) {
                throw "Unexpected offline result in $view / $key ($expected): $message"
            }
            $null = $routed.Add($key)
            $script:serviceChecks++
        }
    } finally {
        $busy.SetValue($window,$false)
        $ops[$prior[0]].IsChecked = $true
    }
}

function Test-AssistantButtons($panel, [string]$view) {
    $choices = $panel.Children[0].Children
    $start = $panel.Children[3]
    $records = @($inventory | Where-Object { $_.View -eq $view })
    if ($choices.Count -ne 10 -or !$choices[0].IsChecked) { throw "Missing default recovery action in $view" }
    try {
        foreach ($choice in $choices) {
            $choice.IsChecked = $true
            $label = $choice.Content
            $show = $label -in 'ADB Sideload (.zip)','Inspect OTA ZIP'
            if (@($choices | Where-Object IsChecked).Count -ne 1 -or
                ($panel.Children[2].Visibility -eq 'Visible') -ne $show) { throw "Unexpected file selector for $label" }
            $busy.SetValue($window,$true)
            $log.Blocks.Clear()
            $start.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            $busy.SetValue($window,$false)
            $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
            if (!$message.Contains('Wait for the current operation')) { throw "Assistant ignored busy state for $label" }
            $coverage = 'Busy'
            if ($label -ne 'Check Sideload Connection') {
                $before = $script:pickCount
                $log.Blocks.Clear()
                $start.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
                $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
                if ($label -eq 'Inspect QCN / EFS') {
                    if ($script:pickCount -ne ($before + 1) -or !$script:pickedFilter.Contains('*.qcn')) { throw 'QCN dialog missing' }
                    $coverage = 'Busy + picker cancel'
                } else {
                    $expected = switch ($label) {
                        'ADB Sideload (.zip)' { 'Select a device in sideload mode' }
                        'Inspect OTA ZIP' { 'Select an OTA ZIP' }
                        default { 'No ADB device' }
                    }
                    if (!$message.Contains($expected)) { throw "Assistant route mismatch in $view / $label" }
                    $coverage = if ($label -eq 'Inspect OTA ZIP') { 'Busy + no file' } else { 'Busy + no device' }
                }
            }
            ($records | Where-Object { $_.Label -eq $label }).Test = $coverage
            $script:assistantChecks++
        }
        ($records | Where-Object Label -eq 'Start').Test = 'Service selection'
    } finally {
        $busy.SetValue($window,$false)
        $choices[0].IsChecked = $true
    }
}

function Test-WorkspaceLayout([string]$name, [bool]$render = $true) {
    if ($render) { $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@()) }
    $viewer = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child
    $startButtons.Clear()
    $visibleOps.Clear()
    Test-ApplicationControls $viewer.Content $name
    Test-ServiceButtons $name
    if ($name -like '*/ Mi Asistan') {
        Test-AssistantButtons $viewer.Content.Children[1].Children[1].Child $name
    } elseif ($name -like '*/ Sideload Toolkit') {
        Test-AssistantButtons $viewer.Content $name
    }
    if ($visibleOps.Count) {
        ($inventory | Where-Object { $_.View -eq $name -and $_.Label -eq 'Start' }).Test = 'Service selection'
    }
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
    if ($name -like 'Xiaomi / Xiaomi Special /*') {
        $localButtons['Root / Boot'].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        if ($type.GetField('_activeSubTab',$flags).GetValue($window) -ne 'Root / Boot') { throw 'Broken Root / Boot shortcut' }
        ($inventory | Where-Object { $_.View -eq $name -and $_.Label -eq 'Root / Boot' }).Test = 'Navigation'
        $type.GetField('_activeSubTab',$flags).SetValue($window,'Xiaomi Special')
        $type.GetMethod('RebuildSubTabs',$flags).Invoke($window,@())
    } elseif ($name -eq 'Xiaomi / Fastboot / Services') {
        $localButtons['Fastboot Flash'].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        if ($type.GetField('_xiaomiFastbootNestedTab',$flags).GetValue($window) -ne 'Fastboot Flash') { throw 'Broken Fastboot Flash shortcut' }
        ($inventory | Where-Object { $_.View -eq $name -and $_.Label -eq 'Fastboot Flash' }).Test = 'Navigation'
    }
}
