using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Pulse;

// Only installed components in fixed machine locations. Never execute a path from
// the web view, PATH, a download folder or a profile. No driver installation.
internal static class VendorVoltage
{
    internal static HardwareKnob Connect(string cpu, Func<bool> safe)
    {
        switch (CpuVoltage.Tool(cpu))
        {
            case "Intel XTU":
                return IntelVoltage.Connect(safe);
            case "AMD Ryzen Master":
                var exe = AmdCli();
                using (var service = new ManagementObject(@"Win32_SystemDriver.Name='AMDRyzenMasterDriverV20'"))
                {
                    try
                    {
                        if (service["Started"] is not true) throw new ManagementException();
                    }
                    catch (ManagementException)
                    {
                        throw new InvalidOperationException("Не найден работающий драйвер Ryzen Master V20. Pulse не устанавливает драйверы.");
                    }
                }
                return VoltageControls.Amd(args=>Run(exe,args),safe);
            default: throw new InvalidOperationException(CpuVoltage.Reason(cpu));
        }
    }

    static string AmdCli()
    {
        foreach (var dir in new[]{@"AMD\RyzenMaster\bin",@"AMD\RyzenMasterSDK\bin"})
        foreach (var file in new[]{"AMDRyzenMasterCLI.exe","AMDRMCLI.exe"})
        {
            var path = Path.Combine(Root,dir,file);
            if (!File.Exists(path)) continue;
            Verify(path,false);
            if (FileVersionInfo.GetVersionInfo(path).OriginalFilename != "AMDRyzenMasterCLI.exe") continue;
            return path;
        }
        throw new InvalidOperationException("Нет AMD Ryzen Master CLI. Обычная версия Ryzen Master может не включать этот компонент. Доступна ручная настройка в утилите.");
    }

    static string Run(string exe,string[] args)
    {
        var start = new ProcessStartInfo(exe) {
            WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false,
            RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true
        };
        start.ArgumentList.Add("-a");
        foreach (var arg in args) start.ArgumentList.Add(arg);
        // Do not inherit per-user SDK paths when invoking an elevated utility.
        var root = Path.GetDirectoryName(start.WorkingDirectory)! + Path.DirectorySeparatorChar;
        start.Environment["AMDRMPATH"]=root;
        start.Environment["AMDRMSDKPATH"]=root;
        start.Environment["PATH"]=Environment.SystemDirectory;
        using var proc = Process.Start(start) ?? throw new InvalidOperationException("Ryzen Master CLI не запустился.");
        var output = proc.StandardOutput.ReadToEndAsync();
        var error = proc.StandardError.ReadToEndAsync();
        if (!proc.WaitForExit(2500))
        {
            proc.Kill();
            throw new TimeoutException("Ryzen Master CLI не ответил. Проверьте настройки в утилите.");
        }
        if (proc.ExitCode != 0 || !Task.WaitAll([output,error],500) || !string.IsNullOrWhiteSpace(error.Result))
            throw new InvalidOperationException("Ошибка Ryzen Master CLI. Проверьте доступ и режим процессора.");
        return output.Result;
    }

    internal static string Root => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) is string s &&
        Path.IsPathFullyQualified(s) ? s : throw new InvalidOperationException("Не найдена папка Program Files.");

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct FileInfo
    {
        public uint Size;
        public string Path;
        public IntPtr Handle, Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Trust
    {
        public uint Size;
        public IntPtr Policy, Client;
        public uint Ui, Revocation, Choice;
        public IntPtr File;
        public uint State;
        public IntPtr Data, Url;
        public uint Flags, Context;
        public IntPtr Signature;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref Trust data);

    internal static void Verify(string path,bool intel)
    {
        const string failure="Не удалось подтвердить подпись или путь компонента производителя.";
        if (!path.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(failure);
        for (string? p=path; p!=null && p.Length>Root.Length; p=Path.GetDirectoryName(p))
            if ((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) throw new InvalidOperationException(failure);
        Guid action = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        FileInfo file = new(){Size=(uint)Marshal.SizeOf<FileInfo>(),Path=path};
        var ptr=Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        Marshal.StructureToPtr(file,ptr,false);
        try
        {
            Trust trust = new(){Size=(uint)Marshal.SizeOf<Trust>(),Ui=2,Choice=1,File=ptr,Flags=0x80};
            if (WinVerifyTrust(-1,ref action,ref trust)!=0) throw new InvalidOperationException(failure);
            // X509CertificateLoader alone cannot extract the leaf from a signed PE.
#pragma warning disable SYSLIB0057
            using var signed=X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var cert=X509CertificateLoader.LoadCertificate(signed.GetRawCertData());
            var name=cert.GetNameInfo(X509NameType.SimpleName,false);
            if (intel ? name is not ("Intel Corporation" or "Intel(R) Corporation") :
                name is not ("Advanced Micro Devices Inc." or "Advanced Micro Devices, Inc." or "Advanced Micro Devices, Inc"))
                throw new InvalidOperationException(failure);
        }
        finally { Marshal.DestroyStructure<FileInfo>(ptr); Marshal.FreeHGlobal(ptr); }
    }
}
