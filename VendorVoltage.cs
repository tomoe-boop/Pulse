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
                // Driver names are versioned. Do not start a stopped driver or
                // assume that a newer GUI necessarily provides the CLI contract.
                using(var query=new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_SystemDriver WHERE Started=TRUE AND Name LIKE 'AMDRyzenMasterDriver%'"))
                using(var services=query.Get())
                {
                    bool running=false;
                    foreach(ManagementObject service in services)
                    using(service)
                    {
                        if(service["Name"] is string name && System.Text.RegularExpressions.Regex.IsMatch(name,
                            @"(?i)^AMDRyzenMasterDriverV(?:[2-9]\d|[1-9]\d{2})$")) running=true;
                    }
                    if(!running) throw new InvalidOperationException("Драйвер Ryzen Master не запущен. Проверьте установку AMD и перезагрузите ПК.");
                }
                return VoltageControls.Amd(args=>Run(exe,args),safe);
            default: throw new InvalidOperationException(CpuVoltage.Reason(cpu));
        }
    }

    static string AmdCli()
    {
        // Locate signed command-line tools only under protected vendor roots.
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in Roots)
        {
            foreach(var sub in new[]{@"AMD\RyzenMaster",@"AMD\RyzenMasterSDK",@"AMD\Ryzen Master",@"AMD\Ryzen Master SDK"})
            {
                var location=Path.Combine(root,sub);
                folders.Add(location);
                foreach(var folder in new[]{"bin","CLI",@"bin\CLI",@"bin\x64",@"Tools\CLI"})
                    folders.Add(Path.Combine(location,folder));
            }
        }
        foreach(var name in new[]{"AMDRMPATH","AMDRMSDKPATH"})
        {
            var value=Environment.GetEnvironmentVariable(name,EnvironmentVariableTarget.Machine);
            if(string.IsNullOrEmpty(value) || !Path.IsPathFullyQualified(value)) continue;
            var folder=Path.GetFullPath(value);
            if(!Roots.Any(root=>folder.StartsWith(Path.Combine(root,"AMD")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))) continue;
            folders.Add(folder);
            folders.Add(Path.Combine(folder,"bin"));
        }
        foreach (var dir in folders)
        foreach (var file in new[]{"AMDRyzenMasterCLI.exe","AMDRMCLI.exe"})
        {
            var path = Path.Combine(dir,file);
            if (!File.Exists(path)) continue;
            Verify(path,false);
            var original=FileVersionInfo.GetVersionInfo(path).OriginalFilename;
            if (string.Equals(original,"AMDRyzenMasterCLI.exe",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(original,"AMDRMCLI.exe",StringComparison.OrdinalIgnoreCase)) return path;
        }
        throw new InvalidOperationException(CpuPackage.InstalledApp(false)==null ?
            "Ryzen Master не найден. Запустите установщик Pulse и выберите утилиту AMD." :
            "Ryzen Master установлен без доступного CLI. Измените напряжение в утилите AMD. Показание Vcore доступно только для чтения.");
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
        var location=new DirectoryInfo(start.WorkingDirectory);
        while(location.Parent!=null && location.Name is "CLI" or "Tools" or "x64" or "bin") location=location.Parent;
        var root=location.FullName+Path.DirectorySeparatorChar;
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

    internal static IEnumerable<string> Roots => new[]{Root,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}
        .Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase);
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
        path=Path.GetFullPath(path);
        string? root=Roots.FirstOrDefault(r=>path.StartsWith(r+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        if (root==null)
            throw new InvalidOperationException(failure);
        for (string? p=path; p!=null && p.Length>root.Length; p=Path.GetDirectoryName(p))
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
