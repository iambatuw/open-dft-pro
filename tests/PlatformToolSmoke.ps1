# Exercise the real process runner and WPF continuations against a local test executable.
$service = $type.GetField('_service',$flags).GetValue($window)
$fixture = (Resolve-Path (Join-Path $PSScriptRoot 'OpenDFT.Tests.exe')).Path
foreach ($field in '_adbPath','_fastbootPath') { $service.GetType().GetField($field,$flags).SetValue($service,$fixture) }
$request = [OpenDFT.SafeActionRequest]::new()
$request.Mode = 'Adb'
$request.ActionId = 'adb_reboot_system'
$request.Serial = 'TEST-ADB'
if (!$service.ExecuteSafeAction($request).Success) { throw 'Fixture rejected a silent successful ADB response' }
$request.Serial = 'TEST-PARTIAL'
$failure = $service.ExecuteSafeAction($request)
if ($failure.Success -or $failure.Error -notlike '*device offline*') { throw 'ADB error with exit code zero accepted' }
$request.Mode = 'Fastboot'
$request.ActionId = 'fastboot_reboot'
$request.Serial = 'TEST-FB'
$failure = $service.ExecuteSafeAction($request)
if ($failure.Success -or $failure.Error -notlike '*unsupported*') { throw 'Fastboot rejection with exit code zero accepted' }
Write-Output 'Passed 3 guarded command response checks against the local fixture.'
$summary = $service.RefreshRadioDiagnostics('TEST-ADB')
if (!$summary.Contains('SIM Slot 2: Voice=IN_SERVICE') -or !$summary.Contains('Baseband: DEMO') -or
    $summary.Contains('DEMO,DEMO') -or $summary.Contains('mServiceState=')) { throw 'Radio summary API and UI output differ' }
$screenDir = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N')))).FullName
$png = Join-Path $screenDir 'test capture.png'
$logPath = Join-Path $screenDir 'test log.txt'
try {
    [IO.File]::WriteAllText($png,'previous')
    if ($service.CaptureScreenshot('TEST-PARTIAL',$png).Success -or [IO.File]::ReadAllText($png) -ne 'previous') {
        throw 'Truncated screenshot replaced an existing file'
    }
    if (!$service.CaptureScreenshot('TEST-ADB',$png).Success -or [IO.File]::ReadAllBytes($png).Length -ne 68 -or
        [IO.Directory]::GetFileSystemEntries($screenDir).Length -ne 1) { throw 'Binary PNG capture failed' }
    Write-Output 'Passed complete and interrupted PNG transfer checks.'
    $script:pickPath = $logPath
    $localButtons['Changelog'].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $localButtons['Save Log'].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    $savedText = [IO.File]::ReadAllText($logPath)
    if (!$savedText.Contains('Changelog')) { throw 'Save Log omitted the displayed message' }
    $lock = [IO.File]::OpenRead($logPath)
    try {
        $localButtons['Save Log'].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        if (![Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text.Contains('Save log failed')) {
            throw 'Failure saving to a locked log file was hidden'
        }
    } finally { $lock.Dispose() }
    if ([IO.File]::ReadAllText($logPath) -ne $savedText) { throw 'Locked log was changed' }
    Write-Output 'Passed Save Log and file-in-use checks.'
} finally {
    $script:pickPath = $null
    [IO.File]::Delete($logPath)
    [IO.File]::Delete($png)
    [IO.Directory]::Delete($screenDir)
}
$simulated = 0
function Set-FixtureTarget([string]$serial) {
    $adbSet.Clear()
    $fbSet.Clear()
    $usbSet.Clear()
    $phone = [OpenDFT.AdbDevice]::new()
    $phone.Serial = $serial
    $phone.State = 'device'
    $adbSet.Add($phone)
    $boot = [OpenDFT.FastbootDevice]::new()
    $boot.Serial = 'TEST-FB'
    $fbSet.Add($boot)
    Set-TestConnections
    $adbCombo.SelectedIndex = 0
    $portList.SelectedIndex = 0
}
function Test-FixtureClick($button, [string]$expected, [string]$status = '100%') {
    if (!$button.IsEnabled) { throw "Cannot run disabled fixture button for $expected" }
    $log.Blocks.Clear()
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $click = if ($button -is [Windows.Controls.MenuItem]) { [Windows.Controls.MenuItem]::ClickEvent } else { [Windows.Controls.Button]::ClickEvent }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    $dispatcher = [Windows.Threading.Dispatcher]::CurrentDispatcher
    if ($status -eq 'Stopped') {
        $active = $service.GetType().GetField('_activeProcess',$flags)
        while (!$active.GetValue($service) -and $timer.ElapsedMilliseconds -lt 2000) { Start-Sleep -Milliseconds 10 }
        if (!$active.GetValue($service)) { throw 'Fixture did not start a process for STOP' }
        $stop.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    }
    while ($busy.GetValue($window) -and $timer.ElapsedMilliseconds -lt 15000) {
        $null = $dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Background,[Action]{})
        Start-Sleep -Milliseconds 10
    }
    $message = [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
    if (!$message.Contains($expected) -or $progress.Text -ne $status -or $busy.GetValue($window) -or
        !$adbCombo.IsEnabled -or !$portList.IsEnabled -or $stop.IsEnabled) {
        throw "Fixture expected $expected ($status), got $($progress.Text) $message"
    }
    if ($message.Contains('mServiceState=') -or $message.Contains('DEMO,DEMO') -or $message.Contains('late output') -or
        $message.Contains('dat=tel:') -or $message.Contains('while idle') -or
        ($status -ne '100%' -and $message.Contains('[Success]'))) { throw "Incorrect diagnostic output: $message" }
    $script:simulated++
}
$previous = [Threading.SynchronizationContext]::Current
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
try {
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Xiaomi)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Xiaomi Special')
    $type.GetField('_activeNestedTab',$flags).SetValue($window,'Security Tools')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $panel = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content
    $xiaomi = $panel.Children[0].Children[1].Children[1].Content.Children
    $modem = $xiaomi[0]
    $noRoot = $xiaomi[2].ContextMenu.Items
    Set-FixtureTarget 'TEST-MTB'
    Test-FixtureClick $modem 'Opened: Xiaomi MTB main screen'
    Test-FixtureClick $modem.ContextMenu.Items[0] 'Opened: Xiaomi MTB main screen'
    Test-FixtureClick $noRoot[1] 'Opened: Xiaomi MTB main screen'
    Test-FixtureClick $noRoot[2] 'Opened: Xiaomi MTB main screen'
    Set-FixtureTarget 'TEST-CIT'
    Test-FixtureClick $noRoot[0] 'Opened: Xiaomi CIT'
    Test-FixtureClick $panel.Children[0].Children[0].Child.Children[1] 'Opened: Xiaomi CIT'
    Set-FixtureTarget 'TEST-REDIRECT'
    Test-FixtureClick $modem 'could not be verified' 'Failed'
    Write-Output 'Passed Xiaomi MTB, Smart Test Config, Auto, Hardware Test and wrong foreground checks.'
    . (Join-Path $PSScriptRoot 'ConnectionSmoke.ps1')
    Set-FixtureTarget 'TEST-ADB'
    $script:pickPath = Join-Path ([IO.Path]::GetTempPath()) (([guid]::NewGuid().ToString('N')) + '.png')
    try {
        Test-FixtureClick $localButtons['Screenshot'] 'Saved:'
        $expectedPng = [IO.File]::ReadAllBytes($script:pickPath)
        if ($expectedPng.Length -ne 68) { throw 'Unexpected WPF screenshot size' }
        Set-FixtureTarget 'TEST-PARTIAL'
        Test-FixtureClick $localButtons['Screenshot'] 'incomplete PNG' 'Failed'
        if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($script:pickPath)) -ne [Convert]::ToBase64String($expectedPng)) {
            throw 'Interrupted WPF screenshot replaced working file'
        }
    } finally {
        [IO.File]::Delete($script:pickPath)
        $script:pickPath = $null
    }
    Set-FixtureTarget 'TEST-ADB'
    $type.GetField('_activeBrand',$flags).SetValue($window,[OpenDFT.BrandTab]::Qualcomm)
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Adb Toolkit')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $start = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content.Children[1]
    $ops = $type.GetField('_radioOps',$flags).GetValue($window)
    foreach ($sample in @(
        @('adb_read','SIM Slot 2: Voice=IN_SERVICE'),@('adb_radio','[286-01]'),@('adb_parts','/data: 20G / 50G'),
        @('adb_foreground','org.example'),@('adb_battery','level: 73'),@('adb_logcat','No errors returned.')
    )) {
        $ops[$sample[0]].IsChecked = $true
        Test-FixtureClick $start $sample[1]
    }
    Set-FixtureTarget 'TEST-PARTIAL'
$ops['adb_logcat'].IsChecked = $true
Test-FixtureClick $start 'old log entry'
    $ops['adb_radio'].IsChecked = $true
    Test-FixtureClick $start 'Registration data unavailable' 'Failed'
    $ops['adb_battery'].IsChecked = $true
    Test-FixtureClick $start 'permission denied' 'Failed'
    Set-FixtureTarget 'TEST-STOP'
    Test-FixtureClick $start 'Stopping current operation' 'Stopped'
    Set-FixtureTarget 'TEST-ADB'
    Test-FixtureClick $start 'level: 73'
    $type.GetField('_activeSubTab',$flags).SetValue($window,'Fastboot Toolkit')
    $type.GetMethod('RenderRightWorkspace',$flags).Invoke($window,@())
    $start = $type.GetField('_rightWorkspace',$flags).GetValue($window).Child.Content.Children[1]
    $table = $type.GetField('_fastbootTable',$flags).GetValue($window)
    $ops['fb_read'].IsChecked = $true
    Test-FixtureClick $start 'Product: fixture'
    $ops['fb_parts'].IsChecked = $true
    Test-FixtureClick $start 'Partitions: 1'
    if ($table.Items[0][0] -ne 'system_a') { throw 'Wrong Fastboot partition display' }
    $ops['fb_slots'].IsChecked = $true
    Test-FixtureClick $start 'Slots: 2'
    if ($table.Items.Count -ne 2) { throw 'Wrong Fastboot slot count' }
    $apk = $type.GetMethod('BuildNestedApkManagerView',$flags).Invoke($window,@())
    $loadApps = $apk.Children[0].Children[2]
    Test-FixtureClick $loadApps 'Packages: 2'
    if ($apk.Children[1].Items.Count -ne 2) { throw 'Package list not populated' }
    Set-FixtureTarget 'TEST-PARTIAL'
    Test-FixtureClick $loadApps 'service unavailable' 'Failed'
    if ($apk.Children[1].Items.Count) { throw 'Failed package query retained stale results' }
    Write-Output "Passed $simulated simulated WPF process and log checks."
} finally { [Threading.SynchronizationContext]::SetSynchronizationContext($previous) }
