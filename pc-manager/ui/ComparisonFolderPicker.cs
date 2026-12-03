using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PCManager {
    // Vista+ Common Item Dialog, opened in the same STA as the owner window.
    // Unlike FolderBrowserDialog this has Explorer's editable address bar and UNC navigation.
    internal static class ComparisonFolderPicker {
        const int Canceled=unchecked((int)0x800704C7);
        const uint PickFolders=0x20, ForceFileSystem=0x40, PathMustExist=0x800, NoRecent=0x02000000;
        const uint FileSystemPath=0x80058000;
        static readonly Guid DialogClass=new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {
            void BindToHandler(IntPtr binding,ref Guid handler,ref Guid iid,out IntPtr obj);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint format,out IntPtr text);
            void GetAttributes(uint mask,out uint attrs);
            void Compare(IShellItem other,uint hint,out int order);
        }
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count,IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events,out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem selected);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string title);
            void GetResult(out IShellItem item);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string name,IntPtr bind,ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
        internal static string Pick(Window owner,string title,string current){
            var dialog=(IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(DialogClass,true));
            try{
                dialog.GetOptions(out uint options);
                dialog.SetOptions(options|PickFolders|ForceFileSystem|PathMustExist|NoRecent);
                dialog.SetTitle(title);
                dialog.SetOkButtonLabel("Klasörü seç");
                // Only seed a local path eagerly; users can paste network locations in the native dialog.
                SeedLocal(dialog,current);
                int result=dialog.Show(new WindowInteropHelper(owner).Handle);
                if(result==Canceled)return null;
                Marshal.ThrowExceptionForHR(result);
                dialog.GetResult(out var selected);
                try{
                    selected.GetDisplayName(FileSystemPath,out IntPtr path);
                    try{return Marshal.PtrToStringUni(path);}
                    finally{Marshal.FreeCoTaskMem(path);}
                }finally{Marshal.ReleaseComObject(selected);}
            }finally{Marshal.ReleaseComObject(dialog);}
        }
        static void SeedLocal(IFileDialog dialog,string current){
            string path=(current??"").Trim().Trim('"');
            if(path.Length<3||path[1]!=':'||path[2]!='\\')return;
            try{
                if(new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed||!Directory.Exists(path))return;
                var guid=typeof(IShellItem).GUID;
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref guid,out var start)!=0||start==null)return;
                try{dialog.SetFolder(start);}finally{Marshal.ReleaseComObject(start);}
            }catch(Exception e) when(e is IOException||e is ArgumentException||e is UnauthorizedAccessException||e is COMException){}
        }
    }
}
