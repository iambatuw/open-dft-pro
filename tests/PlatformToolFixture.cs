using System;
using System.Linq;
using System.Text;

namespace OpenDFT.Tests
{
    // WorkspaceSmoke redirects both tool paths to the test executable. No command is forwarded.
    internal static class PlatformToolFixture
    {
        internal static int Run(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length < 3 || args[0] != "-s") return 2;
            string id = args[1];
            string command = string.Join(" ", args.Skip(2));
            if (id == "TEST-MTB" || id == "TEST-CIT" || id == "TEST-REDIRECT")
            {
                bool cit = id == "TEST-CIT";
                string pkg = cit ? "com.miui.cit" : "com.xiaomi.mtb";
                string name = cit ? ".home.HomeActivity" : ".activity.ModemTestBoxMainActivity";
                string action = cit ? "com.miui.cit.MAGIC_NUMBER" : "android.intent.action.MAIN";
                string target = pkg + "/" + pkg + name;
                if (command == "shell cmd package query-activities --query-flags 1048576 --user current -a " + action + " -p " + pkg)
                    Console.WriteLine("1 activities found:\n  Activity #0:\n    ActivityInfo:\n      name=" + pkg + name +
                        "\n      packageName=" + pkg + "\n      enabled=true exported=true directBootAware=true\n      ApplicationInfo:");
                else if (command == "shell am start -W --user current -a " + action + " -n " + target)
                    Console.WriteLine("Status: ok\nActivity: " + pkg + "/" + name);
                else if (command == "shell dumpsys activity activities")
                    Console.WriteLine("topResumedActivity=ActivityRecord{abc u0 " + (id == "TEST-REDIRECT" ? "com.xiaomi.mtb/.activity.MtbUserPanelActivity" : pkg + "/" + name) + " t1}");
                else return 2;
                return 0;
            }
            if (command == "reboot" && (id == "TEST-FB" || id == "TEST-ADB" || id == "TEST-PARTIAL"))
            {
                if (id == "TEST-FB") Console.Error.WriteLine("Rebooting       FAILED (remote: 'unsupported')");
                if (id == "TEST-PARTIAL") Console.WriteLine("adb: error: device offline");
                return 0;
            }
            if (id == "TEST-FB" && command == "getvar all")
            {
                Console.Error.WriteLine("(bootloader) product:fixture\n(bootloader) serialno:TEST-FB\n(bootloader) current-slot:b\n(bootloader) slot-count:2");
                Console.Error.WriteLine("(bootloader) partition-size:system_a:0x100000\n(bootloader) partition-type:system_a:ext4");
                Console.Error.WriteLine("(bootloader) slot-successful:a:yes\n(bootloader) slot-successful:b:no\nFinished. Total time: 0.100s");
                return 0;
            }
            if (id == "TEST-STOP" && command == "shell dumpsys battery")
            {
                System.Threading.Thread.Sleep(5000);
                Console.WriteLine("late output");
                return 0;
            }
            if (id != "TEST-ADB" && id != "TEST-PARTIAL") return 2;
            if (command == "exec-out screencap -p")
            {
                byte[] image = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                using (var stream = Console.OpenStandardOutput())
                    stream.Write(image, 0, id == "TEST-ADB" ? image.Length : image.Length - 5);
                return 0;
            }
            if (command.StartsWith("shell dumpsys telephony.registry", StringComparison.Ordinal))
            {
                if (id == "TEST-PARTIAL") { Console.Error.WriteLine("Permission Denial"); return 1; }
                if (args.Length != 4 || !command.Contains("Phone Id")) return 2;
                Console.WriteLine("Phone Id=1\nmServiceState={mVoiceRegState=0(IN_SERVICE), mDataRegState=0(IN_SERVICE), mOperatorAlphaLong=Örnek, mOperatorNumeric=28601, mCellBandwidths=[20000], getRilDataRadioTechnology=14(LTE)}\nmDataConnectionState=2");
                return 0;
            }
            switch (command)
            {
                case "shell getprop":
                    Console.WriteLine("[ro.product.brand]: [Fixture]\n[ro.product.device]: [demo]\n[ro.product.model]: [Çift SIM]\n[gsm.version.baseband]: [DEMO,DEMO]");
                    break;
                case "shell dumpsys battery":
                    if (id == "TEST-PARTIAL") { Console.WriteLine("Permission Denial: battery"); return 0; }
                    Console.WriteLine("level: 73\ntemperature: 295");
                    break;
                case "shell df -h":
                case "shell df -h /data":
                    Console.WriteLine("Filesystem Size Used Avail Use% Mounted on\n/dev/block/demo 50G 20G 30G 40% /data");
                    break;
                case "shell dumpsys activity activities":
                    Console.WriteLine("topResumedActivity=ActivityRecord{0 u0 org.example/.Main t1}");
                    break;
                case "shell logcat -d -t 50 '*:E'":
                    if (id == "TEST-PARTIAL") Console.WriteLine("12-01 09:08:07.000 100 101 E Example: Permission Denial: old log entry");
                    break;
                case "shell pm list packages --user 0 -3": Console.WriteLine("package:org.example"); break;
                case "shell pm list packages --user 0 -s": Console.WriteLine("package:org.example.system"); break;
                case "shell pm list packages --user 0 -d":
                    Console.WriteLine(id == "TEST-PARTIAL" ? "Error: service unavailable" : "package:org.example");
                    break;
                default: return 2;
            }
            return 0;
        }
    }
}
