using System.Reflection;
using System.Runtime.InteropServices;

// Shown in the file's Properties > Details and used by antivirus reputation checks.
// Change the version here for each release (it is also shown in Windows' installed apps list).
[assembly: AssemblyTitle("GlucoWin")]
[assembly: AssemblyDescription("GlucoWin - glucose on screen")]
[assembly: AssemblyProduct("GlucoWin")]
[assembly: AssemblyCompany("GlucoWin contributors")]
[assembly: AssemblyCopyright("Copyright (c) 2026 GlucoPC contributors. MIT License.")]
[assembly: AssemblyVersion("2.10.6.0")]
[assembly: AssemblyFileVersion("2.10.6.0")]
[assembly: AssemblyInformationalVersion("2.10.6")]
[assembly: ComVisible(false)]
// Windows' own DLLs are only ever loaded from the System32 folder, never from the folder GlucoWin was started from (F10)
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
