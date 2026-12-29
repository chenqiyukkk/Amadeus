using Microsoft.Win32;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Amadeus
{
    internal static class Login
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "Amadeus.Desktop.Preview";
        const string Prefix = "--login-desktop=";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice info, uint flags);

        internal static string Target(Screen screen)
        {
            var info = new DisplayDevice { cb = Marshal.SizeOf(typeof(DisplayDevice)) };
            if (!EnumDisplayDevices(screen.DeviceName, 0, ref info, 1) || String.IsNullOrEmpty(info.Id))
                return null;
            var b = screen.Bounds;
            var fingerprint = String.Join("|", info.Id, screen.DeviceName, b.X, b.Y, b.Width, b.Height);
            using (var hash = SHA256.Create())
                return Prefix + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(fingerprint))).Replace("-", "");
        }

        internal static Screen RequestedScreen(string[] args)
        {
            var target = args.FirstOrDefault(s => s.StartsWith(Prefix, StringComparison.Ordinal));
            return target == null ? null : Screen.AllScreens.FirstOrDefault(s => Target(s) == target);
        }

        internal static bool IsDesktopRequest(string[] args)
        {
            return args.Any(s => s.StartsWith(Prefix, StringComparison.Ordinal));
        }

        internal static string Command(string option)
        {
            if (option != "--login" && !Regex.IsMatch(option ?? "", @"\A--login-desktop=[0-9A-F]{64}\z"))
                throw new InvalidOperationException("无法确认此屏幕的身份，请使用普通窗口自启。");
            var command = "\"" + Application.ExecutablePath + "\" " + option;
            if (command.Length > 260) throw new InvalidOperationException("启动路径过长，未写入。");
            return command;
        }

        internal static bool Owns(string command)
        {
            return command == null || Regex.IsMatch(command,
                @"\A" + Regex.Escape("\"" + Application.ExecutablePath + "\" ") +
                @"--login(?:-desktop=[0-9A-F]{64})?\z", RegexOptions.IgnoreCase);
        }

        internal static string Read()
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, Name, null) as string;
        }

        internal static void Change(string command)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                object current = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (current != null && (!(current is string) || !Owns((string)current)))
                    throw new InvalidOperationException("已有同名启动项，已保留原设置。");
                if (command == null) key.DeleteValue(Name, false);
                else key.SetValue(Name, command, RegistryValueKind.String);
            }
        }
    }
}
