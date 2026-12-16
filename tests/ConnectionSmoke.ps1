# Called from PlatformToolSmoke with fake tool paths and the WPF dispatcher active.
# No platform process or WMI query is used to produce these snapshots.
$scanType = $type.GetNestedType('ConnectionScan',[Reflection.BindingFlags]::NonPublic)
$pending = $type.GetField('_pendingScan',$flags)
$report = $type.GetField('_reportScan',$flags)
$version = $type.GetField('_operationVersion',$flags)
$applyScan = $type.GetMethod('ApplyScanAsync',$flags)
$refresh = $type.GetMethod('RefreshAllConnectionsAsync',$flags)
$scanField = $type.GetField('_scanner',$flags)
$savedScanner = $scanField.GetValue($window)
$scanField.SetValue($window,$null)
function Start-OpenDftTestScan([bool]$verboseScan = $false) {
    $snapshot = [Activator]::CreateInstance($scanType,$true)
    $a = [Threading.Tasks.TaskCompletionSource[Collections.Generic.List[OpenDFT.AdbDevice]]]::new()
    $b = [Threading.Tasks.TaskCompletionSource[Collections.Generic.List[OpenDFT.FastbootDevice]]]::new()
    $p = [Threading.Tasks.TaskCompletionSource[Collections.Generic.List[OpenDFT.ComPortInfo]]]::new()
    $scanType.GetField('Adb',$flags).SetValue($snapshot,$a.Task)
    $scanType.GetField('Fastboot',$flags).SetValue($snapshot,$b.Task)
    $scanType.GetField('Usb',$flags).SetValue($snapshot,$p.Task)
    $report.SetValue($window,$verboseScan)
    $work = $applyScan.Invoke($window,@($snapshot,$version.GetValue($window)))
    $pending.SetValue($window,$work)
    return @{ Adb=$a; Fastboot=$b; Usb=$p; Work=$work; Snapshot=$snapshot }
}
function Complete-OpenDftTestScan($scan,$phones,$boots,$usbDevices) {
    $scan.Adb.SetResult($phones)
    $scan.Fastboot.SetResult($boots)
    $scan.Usb.SetResult($usbDevices)
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while (!$scan.Work.IsCompleted -and $deadline.ElapsedMilliseconds -lt 2000) {
        $null = [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Windows.Threading.DispatcherPriority]::Background,[Action]{})
    }
    if (!$scan.Work.IsCompleted) { throw 'Test scan did not finish' }
    if ($scan.Work.IsFaulted) { throw $scan.Work.Exception }
}
function Read-OpenDftTestLog {
    return [Windows.Documents.TextRange]::new($log.ContentStart,$log.ContentEnd).Text
}
try {
    Set-FixtureTarget 'TEST-MTB'
    $emptyPhones = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
    $emptyBoot = [Collections.Generic.List[OpenDFT.FastbootDevice]]::new()
    $emptyUsb = [Collections.Generic.List[OpenDFT.ComPortInfo]]::new()
    $late = Start-OpenDftTestScan
    $joined = $refresh.Invoke($window,@($false))
    if (![Object]::ReferenceEquals($late.Work,$joined) -or !$report.GetValue($window)) { throw 'Overlapping scans were not combined' }
    Test-FixtureClick $modem 'Opened: Xiaomi MTB main screen'
    Complete-OpenDftTestScan $late $emptyPhones $emptyBoot $emptyUsb
    if ($adbCombo.SelectedIndex -ne 0 -or $adbCombo.Text -notlike '*TEST-MTB*' -or (Read-OpenDftTestLog).Contains('target changed')) {
        throw 'Stale scan discarded the selected device after a successful test screen launch'
    }
    $log.Blocks.Clear()
    $watch = [Windows.Controls.SelectionChangedEventHandler]{ param($sender,$evt) $script:selectionEvents++ }
    $script:selectionEvents = 0
    $adbCombo.Add_SelectionChanged($watch)
    try {
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $fbSet $emptyUsb
        if (Read-OpenDftTestLog) { throw 'Stable AUTO scan generated spurious connection output' }
        $usbOnly = [OpenDFT.ComPortInfo]::new()
        $usbOnly.PnpDeviceId = 'USB\VID_2717&PID_FAKE'
        $usbOnly.Name = 'Android ADB Interface'
        $usbOnly.ChipHint = 'Xiaomi USB'
        $adapters = [Collections.Generic.List[OpenDFT.ComPortInfo]]::new()
        $adapters.Add($usbOnly)
        # Reset the previous Fastboot fixture before modelling a new USB-only session.
        $portList.SelectedIndex = -1
        $type.GetField('_choosePort',$flags).SetValue($window,$false)
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
        if ($script:selectionEvents -ne 0) { throw 'An unchanged ADB selector was cleared by USB refresh' }
        if ($portList.SelectedIndex -ne 0 -or $diagTarget.Invoke($window,@())) { throw 'Expected the passive USB interface only' }
        if (!(Read-OpenDftTestLog).Contains('USB/COM: 1 | DIAG: 0')) { throw 'USB interface incorrectly reported as Diagnostics' }
        $log.Blocks.Clear()
        $type.GetMethod('ExplainDiagSelection',$flags).Invoke($window,@())
        if (!(Read-OpenDftTestLog).Contains('No Diagnostics COM port detected')) { throw 'Absent COM port diagnosis missing' }
        $diagnostic = [OpenDFT.ComPortInfo]::new()
        $diagnostic.PnpDeviceId = 'USB\VID_05C6&PID_FAKE'
        $diagnostic.Name = 'Qualcomm HS-USB Diagnostics (COM8)'
        $diagnostic.ChipHint = 'Qualcomm'
        $diagnostic.ComPort = 'COM8'
        $adapters.Add($diagnostic)
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
        if ($diagTarget.Invoke($window,@()).ComPort -ne 'COM8' -or !(Read-OpenDftTestLog).Contains('DIAG: 1')) {
            throw 'Single Diagnostics port mixed with USB interfaces was not recognized'
        }
        $adapters.Reverse()
        $log.Blocks.Clear()
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
        if ((Read-OpenDftTestLog) -or $diagTarget.Invoke($window,@()).ComPort -ne 'COM8') { throw 'WMI reordering triggered a reconnect' }
        $portList.SelectedIndex = 1
        $diagnostic2 = [OpenDFT.ComPortInfo]::new()
        $diagnostic2.ComPort = 'COM9'
        $diagnostic2.Name = 'Qualcomm HS-USB Diagnostics (COM9)'
        $diagnostic2.PnpDeviceId = 'USB\VID_05C6&PID_OTHER'
        $diagnostic2.ChipHint = 'Qualcomm'
        $adapters.Add($diagnostic2)
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
        if ($diagTarget.Invoke($window,@()) -or $portList.Text -notlike '*ADB Interface*') { throw 'A manual USB selection was overwritten by Diagnostics' }
        $log.Blocks.Clear()
        $type.GetMethod('ExplainDiagSelection',$flags).Invoke($window,@())
        if (!(Read-OpenDftTestLog).Contains('COM8, COM9')) { throw 'Ambiguous selection omitted available Diagnostics ports' }
        $null = $adapters.Remove($diagnostic2)
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
        if ($diagTarget.Invoke($window,@())) { throw 'Remaining Diagnostics port overrode a manual selection' }
    } finally { $adbCombo.Remove_SelectionChanged($watch) }
    foreach ($sample in @(@('unauthorized','allow USB debugging'),@('offline','ADB is offline'),@('recovery','Start Android'))) {
        $phones = [Collections.Generic.List[OpenDFT.AdbDevice]]::new()
        $phone = [OpenDFT.AdbDevice]::new()
        $phone.Serial = 'TEST-MTB'
        $phone.State = $sample[0]
        $phones.Add($phone)
        Complete-OpenDftTestScan (Start-OpenDftTestScan) $phones $emptyBoot $adapters
        Test-OfflineButton $modem 'Enable Diag' $sample[1]
    }
    Complete-OpenDftTestScan (Start-OpenDftTestScan) $adbSet $emptyBoot $adapters
    $adbCombo.SelectedIndex = -1
    Test-OfflineButton $modem 'Enable Diag' 'Select your device in the ADB list'
    $adbCombo.SelectedIndex = 0
    $busy.SetValue($window,$true)
    try { Test-OfflineButton $modem 'Enable Diag' 'Wait for the current operation' }
    finally { $busy.SetValue($window,$false) }
    Write-Output 'Passed delayed AUTO, overlapping scans, stable ADB selection, USB/COM counts and connection state messages.'
} finally {
    $scanField.SetValue($window,$savedScanner)
    $pending.SetValue($window,$null)
}
