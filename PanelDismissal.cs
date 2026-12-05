using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

public partial class Tile {
    const int WmInput=0x00ff;
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice { public ushort Page,Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)]
    struct InputHeader { public uint Type,Size; public IntPtr Device,Param; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct MouseData { [FieldOffset(4)] public ushort Buttons; }
    [StructLayout(LayoutKind.Sequential)]
    struct MousePacket { public InputHeader Header; public MouseData Mouse; }
    [DllImport("user32")] static extern bool RegisterRawInputDevices(ref RawDevice device,uint count,uint size);
    [DllImport("user32")] static extern uint GetRawInputData(IntPtr input,uint command,out MousePacket packet,ref uint size,uint headerSize);
    [DllImport("user32")] static extern uint GetMessagePos();
    [DllImport("user32")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr window,uint flag);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr window,uint command);
    [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32")] static extern int GetWindowLong(IntPtr window,int index);
    static readonly uint DeviceSize=(uint)Marshal.SizeOf(typeof(RawDevice));
    static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(InputHeader));
    static readonly uint PacketSize=(uint)Marshal.SizeOf(typeof(MousePacket));
    HwndSource outsideSource;
    delegate void OverlayEvent(IntPtr hook,uint eventType,IntPtr hwnd,int objectId,int childId,uint thread,uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,OverlayEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr hook);
    OverlayEvent overlayCallback;
    IntPtr foregroundWatch,reorderWatch;
    bool overlayOrderQueued,repairingOverlayOrder;
    int overlayOrderRepairs;
    void QueueOverlayOrder(){
        if(closingTile||overlayOrderQueued||repairingOverlayOrder)return;
        overlayOrderQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate{overlayOrderQueued=false;if(!closingTile)EnsureOverlayOrder();}));
    }
    void WatchOverlayWindow(Window overlay){
        var source=HwndSource.FromHwnd(new WindowInteropHelper(overlay).Handle);
        if(source!=null)source.AddHook(OverlayWindowMessage);
    }
    IntPtr OverlayWindowMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message==0x47||message==0x86)QueueOverlayOrder(); // WM_WINDOWPOSCHANGED / WM_NCACTIVATE
        return IntPtr.Zero;
    }
    void StartOverlayWatch(){
        if(overlayCallback!=null)return;
        WatchOverlayWindow(this);
        overlayCallback=delegate(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time){
            // Top-level Z-order events can name the desktop parent, not the taskbar itself.
            // Shell builds use both OBJID_WINDOW and OBJID_CLIENT for this notification.
            QueueOverlayOrder();
        };
        foregroundWatch=SetWinEventHook(3,3,IntPtr.Zero,overlayCallback,0,0,0);
        reorderWatch=SetWinEventHook(0x8004,0x8004,IntPtr.Zero,overlayCallback,0,0,0);
    }
    void StopOverlayWatch(){
        if(foregroundWatch!=IntPtr.Zero)UnhookWinEvent(foregroundWatch);
        if(reorderWatch!=IntPtr.Zero)UnhookWinEvent(reorderWatch);
        foregroundWatch=reorderWatch=IntPtr.Zero;overlayCallback=null;
    }
    static bool IsAboveWindow(IntPtr candidate,IntPtr target){
        if(candidate==IntPtr.Zero||target==IntPtr.Zero||candidate==target)return false;
        int count=0;for(var current=GetWindow(target,3);current!=IntPtr.Zero&&count++<512;current=GetWindow(current,3))if(current==candidate)return true;
        return false;
    }
    bool RaisePastShell(Window overlay,IntPtr shell,IntPtr secondary){
        var handle=VisibleHandle(overlay);if(handle==IntPtr.Zero||overlay.Opacity<=0)return false;
        if(!IsAboveWindow(shell,handle)&&!IsAboveWindow(secondary,handle))return false;
        if(overlay.Topmost&&(GetWindowLong(handle,-20)&8)==0)overlay.Topmost=false;
        overlay.Topmost=true;
        SetWindowPos(handle,new IntPtr(-1),0,0,0,0,0x13);overlayOrderRepairs++;return true;
    }
    void EnsureOverlayOrder(){
        if(closingTile||repairingOverlayOrder)return;
        repairingOverlayOrder=true;
        try{
            var shell=FindWindow("Shell_TrayWnd",null);
            bool moved=RaisePastShell(this,shell,IntPtr.Zero);
            bool floated=RaisePastShell(floatWindow,shell,IntPtr.Zero);
            for(var secondary=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_SecondaryTrayWnd",null);secondary!=IntPtr.Zero;secondary=FindWindowEx(IntPtr.Zero,secondary,"Shell_SecondaryTrayWnd",null)){
                moved=RaisePastShell(this,secondary,IntPtr.Zero)||moved;
                floated=RaisePastShell(floatWindow,secondary,IntPtr.Zero)||floated;
            }
            if(moved&&!floated&&VisibleHandle(floatWindow)!=IntPtr.Zero){SetWindowPos(VisibleHandle(floatWindow),new IntPtr(-1),0,0,0,0,0x13);floated=true;}
            if(moved||floated){
                if(tileBlur!=null)tileBlur.Sync();if(floatBlur!=null)floatBlur.Sync();
                foreach(var panel in new[]{detail,settings,picker,flyout})if(VisibleHandle(panel)!=IntPtr.Zero&&panel.Topmost)SetWindowPos(VisibleHandle(panel),new IntPtr(-1),0,0,0,0,0x13);
            }
        }finally{repairingOverlayOrder=false;}
    }

    void UpdateOutsideClicks(){
        if(closingTile || (settings==null && flyout==null && (detail==null || detail.Topmost))){
            StopOutsideClicks();return;
        }
        if(outsideSource!=null)return;
        var src=PresentationSource.FromVisual(this) as HwndSource;
        if(src==null)src=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        if(src==null)return;
        var mouse=new RawDevice{Page=1,Usage=2,Flags=0x100,Target=src.Handle}; // RIDEV_INPUTSINK
        if(RegisterRawInputDevices(ref mouse,1,DeviceSize)){
            src.AddHook(OutsideMouseMessage);outsideSource=src;
        }
    }
    void StopOutsideClicks(){
        if(outsideSource==null)return;
        var mouse=new RawDevice{Page=1,Usage=2,Flags=1}; // RIDEV_REMOVE
        RegisterRawInputDevices(ref mouse,1,DeviceSize);
        if(!outsideSource.IsDisposed)outsideSource.RemoveHook(OutsideMouseMessage);
        outsideSource=null;
    }
    static IntPtr VisibleHandle(Window w){
        return w!=null && w.IsVisible?new WindowInteropHelper(w).Handle:IntPtr.Zero;
    }
    IntPtr OutsideMouseMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message!=WmInput)return IntPtr.Zero;
        uint size=PacketSize;MousePacket packet;
        if(GetRawInputData(lp,0x10000003,out packet,ref size,HeaderSize)!=PacketSize ||
            packet.Header.Type!=0 || (packet.Mouse.Buttons&0x155)==0)return IntPtr.Zero;
        uint xy=GetMessagePos();
        var point=new System.Drawing.Point(unchecked((short)xy),unchecked((short)(xy>>16)));
        var hit=GetAncestor(WindowFromPoint(point),2);
        if(hit==IntPtr.Zero)return IntPtr.Zero;
        var menu=flyout;var options=settings;var summary=detail;
        bool inMenu=hit==VisibleHandle(menu),inside=false;
        for(IntPtr window=hit;window!=IntPtr.Zero;window=GetWindow(window,4)){
            if(window==VisibleHandle(this) || window==VisibleHandle(floatWindow) || window==VisibleHandle(summary)
                || window==VisibleHandle(options) || window==VisibleHandle(picker) || window==VisibleHandle(menu)){
                inside=true;break;
            }
        }
        if(inside && (menu==null || inMenu))return IntPtr.Zero;
        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
            if(menu!=null && menu==flyout && !inMenu)menu.Close();
            if(inside || (options!=null && options==settings && !IsWindowEnabled(VisibleHandle(options))))return;
            if(options!=null && options==settings)options.Close();
            if(summary!=null && summary==detail && !summary.Topmost)summary.Close();
        }));
        return IntPtr.Zero; // The destination still receives the original click.
    }
}
