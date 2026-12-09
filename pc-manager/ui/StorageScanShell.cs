using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace PCManager {
    internal static class StorageScanShell {
        internal static void Open(string path){
            using(Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="open"})){}
        }
        internal static void Copy(string path){
            var data=new DataObject();
            var paths=new StringCollection{path};
            data.SetFileDropList(paths);
            // DROPEFFECT_COPY, not the cut/move flag.
            data.SetData("Preferred DropEffect",new MemoryStream(new byte[]{1,0,0,0},false));
            Clipboard.SetDataObject(data,true);
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct DeleteOperation {
            internal IntPtr Owner;
            internal uint Function;
            internal IntPtr From,To;
            internal ushort Flags;
            internal int Aborted;
            internal IntPtr NameMappings,ProgressTitle;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHFileOperationW(ref DeleteOperation operation);
        internal static bool Recycle(IntPtr owner,string fullPath){
            const uint FO_DELETE=3;
            const ushort FOF_ALLOWUNDO=0x0040,FOF_WANTNUKEWARNING=0x4000;
            // SHFileOperation requires a double-NUL terminated absolute path.
            // If recycling is unavailable, Windows must display its own warning;
            // don't disable any Shell warnings or fall back to File.Delete.
            IntPtr source=Marshal.StringToHGlobalUni(fullPath+"\0");
            try{
                var operation=new DeleteOperation{Owner=owner,Function=FO_DELETE,From=source,
                    Flags=FOF_ALLOWUNDO|FOF_WANTNUKEWARNING};
                int result=SHFileOperationW(ref operation);
                if(operation.Aborted!=0||result==1223)return false;
                if(result!=0)throw new Win32Exception(result,"Windows seçili öğeyi silemedi (kod "+result+").");
                return true;
            }finally{Marshal.FreeHGlobal(source);}
        }
    }
}
