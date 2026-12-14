using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace OpenDFT.Tests
{
    internal static class FirmwareInspectorTests
    {
        private static bool Reject(Action test)
        {
            try { test(); return false; }
            catch (InvalidDataException) { return true; }
        }

        private static void UpdatePacCrc(byte[] data)
        {
            BitConverter.GetBytes(FirmwareInspector.Arc(0, data, 2120)).CopyTo(data, 2120);
            var tail = data.Skip(2124).ToArray();
            BitConverter.GetBytes(FirmwareInspector.Arc(0, tail, tail.Length)).CopyTo(data, 2122);
        }

        private static byte[] Pac()
        {
            var data = new byte[2124 + 2580 + 10];
            BitConverter.GetBytes(data.Length).CopyTo(data, 48);
            BitConverter.GetBytes(0xfffafffau).CopyTo(data, 2116);
            BitConverter.GetBytes(1).CopyTo(data, 1076);
            BitConverter.GetBytes(2124).CopyTo(data, 1080);
            BitConverter.GetBytes(2580).CopyTo(data, 2124);
            Encoding.Unicode.GetBytes("TEST").CopyTo(data, 52);
            Encoding.Unicode.GetBytes("system.img").CopyTo(data, 2124 + 516);
            BitConverter.GetBytes(10).CopyTo(data, 2124 + 1540);
            BitConverter.GetBytes(2124 + 2580).CopyTo(data, 2124 + 1552);
            UpdatePacCrc(data);
            return data;
        }

        private static byte[] Tar()
        {
            var data = new byte[2048];
            Encoding.ASCII.GetBytes("sample.img").CopyTo(data, 0);
            Encoding.ASCII.GetBytes("00000000004").CopyTo(data, 124);
            Encoding.ASCII.GetBytes("        ").CopyTo(data, 148);
            data[156] = (byte)'0';
            int checksum = data.Take(512).Sum(b => (int)b);
            Encoding.ASCII.GetBytes(Convert.ToString(checksum, 8).PadLeft(6, '0') + "\0 ").CopyTo(data, 148);
            data[512] = 42;
            return data;
        }

        public static void Run(Action<bool, string> check)
        {
            check(FirmwareInspector.Arc(0, Encoding.ASCII.GetBytes("123456789"), 9) == 0xBB3D, "CRC-16 ARC check vector");
            byte[] pac = Pac();
            check(FirmwareInspector.InspectPac(new MemoryStream(pac), () => false).Last().Contains("system.img"), "PAC table and both CRCs");
            pac[51] ^= 1;
            check(Reject(() => FirmwareInspector.InspectPac(new MemoryStream(pac), () => false)), "Reject incorrect PAC length");
            pac = Pac(); pac[100] ^= 1;
            check(Reject(() => FirmwareInspector.InspectPac(new MemoryStream(pac), () => false)), "Reject bad PAC header CRC");
            pac = Pac(); pac[pac.Length - 1] ^= 1;
            check(Reject(() => FirmwareInspector.InspectPac(new MemoryStream(pac), () => false)), "Reject bad PAC data CRC");
            pac = Pac(); pac[2124 + 1536] = 1; UpdatePacCrc(pac);
            check(Reject(() => FirmwareInspector.InspectPac(new MemoryStream(pac), () => false)), "Reject 64-bit PAC offset beyond package");
            pac = Pac(); pac[1076] = 5; UpdatePacCrc(pac);
            check(Reject(() => FirmwareInspector.InspectPac(new MemoryStream(pac), () => false)), "Reject truncated PAC table");
            byte[] tar = Tar();
            check(FirmwareInspector.InspectTar(new MemoryStream(tar), false, () => false).Single().Contains("sample.img"), "TAR header, data and terminator");
            using (var hash = MD5.Create())
            {
                var suffix = BitConverter.ToString(hash.ComputeHash(tar)).Replace("-", "").ToLowerInvariant() + "  AP.tar\n";
                var package = tar.Concat(Encoding.ASCII.GetBytes(suffix)).ToArray();
                check(FirmwareInspector.InspectTar(new MemoryStream(package), true, () => false).Count == 1, "Odin MD5 with filename");
                package[512] ^= 1;
                check(Reject(() => FirmwareInspector.InspectTar(new MemoryStream(package), true, () => false)), "Reject mismatched Odin MD5");
            }
            check(Reject(() => FirmwareInspector.InspectTar(new MemoryStream(tar), true, () => false)), "Reject missing MD5");
            check(Reject(() => FirmwareInspector.InspectTar(new MemoryStream(tar, 0, 514), false, () => false)), "Reject truncated TAR payload");
            check(Reject(() => FirmwareInspector.InspectTar(new MemoryStream(new byte[1024]), false, () => false)), "Reject empty TAR");
            tar[5] ^= 1;
            check(Reject(() => FirmwareInspector.InspectTar(new MemoryStream(tar), false, () => false)), "Reject TAR header checksum");
            bool stopped = false;
            try { FirmwareInspector.InspectPac(new MemoryStream(Pac()), () => true); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped, "Firmware inspection respects STOP");
        }
    }
}
