using System;
using System.IO;
using System.Runtime.InteropServices;

partial class Guard
{
    // Use the dedicated shell recycling method, never a delete operation with optional undo.
    // The unused interface slots keep the native vtable layout from ShObjIdl_core.h.
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMaintenanceItem
    {
        void BindToHandler(IntPtr context,in Guid handler,in Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IMaintenanceSource source);
    }

    [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMaintenanceSource
    {
        void Advise(IntPtr sink,out uint cookie);
        void Unadvise(uint cookie);
        void SetProperties(IntPtr properties);
        void OpenItem(IMaintenanceItem item,uint flags,in Guid iid,out IntPtr result);
        void MoveItem(IMaintenanceItem item,IMaintenanceItem dest,IntPtr name,uint flags,out IntPtr result);
        void RecycleItem(IMaintenanceItem item,IMaintenanceItem recycleBin,uint flags,out IMaintenanceItem result);
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false,EntryPoint="SHCreateItemFromParsingName")]
    static extern void MaintenanceItem(string path,IntPtr context,in Guid iid,out IMaintenanceItem item);
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false,EntryPoint="SHGetKnownFolderItem")]
    static extern void MaintenanceKnownItem(in Guid folder,uint flags,IntPtr token,in Guid iid,out IMaintenanceItem item);

    static bool MaintenanceRecycle(MaintenanceFile entry)
    {
        var iid=typeof(IMaintenanceItem).GUID;
        var recycle=new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
        var transfer=new Guid("D5E346A1-F753-4932-B403-4574800E2498");
        IMaintenanceItem original=null,folder=null,bin=null,result=null;
        IMaintenanceSource source=null;
        try {
            if(!MaintenanceCanRecycle(entry))return false;
            MaintenanceItem(entry.Root.Path,IntPtr.Zero,iid,out folder);
            MaintenanceItem(entry.Path,IntPtr.Zero,iid,out original);
            MaintenanceKnownItem(recycle,0,IntPtr.Zero,iid,out bin);
            folder.BindToHandler(IntPtr.Zero,transfer,typeof(IMaintenanceSource).GUID,out source);
            if(!MaintenanceCanRecycle(entry))return false;
            source.RecycleItem(original,bin,0,out result);
            return result!=null && !File.Exists(entry.Path);
        } catch(Exception) { return false; }
        finally {
            foreach(var item in new object[]{result,source,bin,original,folder})
                if(item!=null && Marshal.IsComObject(item))Marshal.ReleaseComObject(item);
        }
    }
}
