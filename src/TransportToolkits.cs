using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace OpenDFT
{
    public sealed partial class MainWindow
    {
        private string[] _scanErrors = new string[3];
        private ListView _fastbootTable;

        private static async Task<List<T>> ScanTransportAsync<T>(Func<List<T>> scan, string[] errors, int index)
        {
            try { return await Task.Run(scan); }
            catch (Exception ex)
            {
                errors[index] = ex.Message;
                return new List<T>();
            }
        }

        private void RenderTransportToolkit(bool fastboot, bool combined)
        {
            var stack = new StackPanel();
            if (combined)
            {
                var tabs = new WrapPanel();
                tabs.Children.Add(NavigationTab("Adb Toolkit", !fastboot, 11, () => RenderTransportToolkit(false, true)));
                tabs.Children.Add(NavigationTab("Fastboot Toolkit", fastboot, 11, () => RenderTransportToolkit(true, true)));
                stack.Children.Add(tabs);
            }
            var ops = fastboot ? new[] {
                Tuple.Create("fb_read", "Read Info"),
                Tuple.Create("fb_parts", "Partition Manager"),
                Tuple.Create("fb_slots", "Slot Status"),
                Tuple.Create("fb_slot_a", "Active Slot A"),
                Tuple.Create("fb_slot_b", "Active Slot B"),
                Tuple.Create("fb_reb_sys", "Reboot System"),
                Tuple.Create("fb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("fb_reb_fbd", "Reboot Fastbootd"),
                Tuple.Create("fb_reb_rec", "Reboot Recovery"),
                Tuple.Create("fb_erase_cache", "Erase Cache…")
            } : new[] {
                Tuple.Create("adb_read", "Read Info"),
                Tuple.Create("adb_radio", "Network & SIM"),
                Tuple.Create("adb_parts", "Mounted Partitions"),
                Tuple.Create("adb_avb", "Bootloader & AVB"),
                Tuple.Create("adb_battery", "Battery"),
                Tuple.Create("adb_foreground", "Foreground App"),
                Tuple.Create("adb_shot", "Screenshot"),
                Tuple.Create("adb_logcat", "Logcat Errors"),
                Tuple.Create("adb_reb_sys", "Reboot System"),
                Tuple.Create("adb_reb_bl", "Reboot Bootloader"),
                Tuple.Create("adb_reb_fbd", "Reboot Fastbootd"),
                Tuple.Create("adb_reb_rec", "Reboot Recovery"),
                Tuple.Create("adb_reb_side", "Reboot Sideload"),
                Tuple.Create("adb_drm", "DRM / Widevine"),
                Tuple.Create("adb_temproot", "Kernel & GKI"),
                Tuple.Create("ports_scan", "Scan PORT")
            };
            var group = CreateDftGroupBox("Process");
            group.Content = CreateRadioOperationGrid(ops);
            stack.Children.Add(group);
            var start = CreateDftBlueButton("Start", 29, "\uE90F");
            start.Margin = new Thickness(0, 8, 0, 8);
            start.Click += async (sender, args) => await ExecuteSelectedRadioOpAsync();
            stack.Children.Add(start);
            if (fastboot)
            {
                _fastbootTable = new ListView { Height = 220, Visibility = Visibility.Collapsed };
                stack.Children.Add(_fastbootTable);
            }
            SetWorkspace(stack, true);
        }

        private async Task ShowFastbootTableAsync(bool slots)
        {
            if (_isBusy || _isScanning) return;
            string serial = SelectedFastbootSerial();
            var table = _fastbootTable;
            if (table != null) table.Visibility = Visibility.Collapsed;
            if (serial == null) { AppendLogRaw("#D32F2F", "Select the Fastboot device in the PORT list."); return; }
            StartOperationRaw(slots ? "Slot Status" : "Partition Manager", true);
            bool complete = false;
            try
            {
                var info = await Task.Run(() => _service.ReadFastbootInfo(serial));
                string[] labels = slots ? new[] { "Slot", "Successful", "Unbootable", "Retries" }
                    : new[] { "Partition", "Size (bytes)", "Type", "Logical" };
                var rows = OutputParsers.FastbootRows(info, slots);
                if (slots && !string.IsNullOrEmpty(info.CurrentSlot)) AppendLogField("Active slot", info.CurrentSlot);
                if (rows.Count == 0) throw new IOException("Fastboot did not report " + (slots ? "slot health." : "partition details."));
                if (serial != SelectedFastbootSerial() || table != _fastbootTable || table == null)
                    throw new IOException("Target or view changed. Scan again.");
                var view = new GridView();
                for (int i = 0; i < labels.Length; i++)
                    view.Columns.Add(new GridViewColumn { Header = labels[i], Width = i == 0 ? 160 : 116,
                        DisplayMemberBinding = new Binding("[" + i + "]") });
                table.View = view;
                table.ItemsSource = rows;
                table.Visibility = Visibility.Visible;
                AppendLogField(slots ? "Slots" : "Partitions", rows.Count.ToString());
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task InspectOtaAsync(string path)
        {
            if (!File.Exists(path)) { AppendLogRaw("#D32F2F", "Select an OTA ZIP first."); return; }
            StartOperationRaw("Inspect OTA ZIP", true);
            bool complete = false;
            try
            {
                var fields = await Task.Run(() => OutputParsers.InspectOta(path));
                foreach (var field in fields) AppendLogField(field.Key, field.Value);
                AppendLogField("Signature", "Not checked");
                complete = true;
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private bool HasAndroid(string serial)
        {
            return serial != null && SelectedAdbSerial() == serial && _adbDevices[_adbCombo.SelectedIndex].State == "device";
        }

        private async Task ReadForegroundAsync()
        {
            string serial = SelectedAdbSerial();
            if (_isScanning || _isBusy || !HasAndroid(serial)) { AppendLogRaw("#D32F2F", "Select an authorized ADB device while idle."); return; }
            StartOperationRaw("Foreground App", true);
            bool complete = false;
            try
            {
                foreach (var command in new[] { "dumpsys activity activities", "dumpsys window windows" })
                {
                    var result = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, command));
                    if (_service.IsCancelled) return;
                    string app = result.Success ? OutputParsers.ForegroundPackage(result.Stdout) : null;
                    if (app == null) continue;
                    AppendLogField("Package", app);
                    complete = true;
                    return;
                }
                AppendLogRaw("#D32F2F", "No foreground application reported.");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!complete); }
        }

        private async Task OpenHardwareTestAsync()
        {
            string serial = SelectedAdbSerial();
            if (_isBusy || _isScanning || !HasAndroid(serial)) { AppendLogRaw("#D32F2F", "Select an authorized ADB device while idle."); return; }
            bool opened = false;
            StartOperationRaw("Hardware Test (Xiaomi)", true);
            try
            {
                var packages = await Task.Run(() => _service.ReadRawShellDiagnostic(serial, "pm list packages -s com.miui.cit"));
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                if (packages.Success && OutputParsers.ParsePackageList(packages.Stdout, true, false).Any(p => p.PackageName == "com.miui.cit"))
                {
                    var test = await Task.Run(() => _service.ReadRawShellDiagnostic(serial,
                        "am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -p com.miui.cit"));
                    opened = OutputParsers.ActivityOpened(test);
                }
                if (_service.IsCancelled || !HasAndroid(serial)) return;
                if (!opened)
                {
                    var settings = await Task.Run(() => _service.ReadRawShellDiagnostic(serial,
                        "am start -W -a android.settings.DEVICE_INFO_SETTINGS"));
                    opened = OutputParsers.ActivityOpened(settings);
                    if (!opened) throw new IOException("Open About phone manually to access hardware tests.");
                    AppendLogField("About phone", "Tap Kernel version repeatedly to open hardware tests.");
                }
                else AppendLogField("Hardware Test", "Opened");
                AppendLogRaw("#444444", "If available, select Smart Test Config on the phone. Use Scan PORT to refresh.");
            }
            catch (Exception ex) { AppendLogRaw("#D32F2F", ex.Message); }
            finally { EndOperation(!opened); }
        }
    }
}
