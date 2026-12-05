using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

// Formats: https://github.com/MoFeng2223/BrimDeck/blob/v1.3.3/src/BrimDeck.Core/DeviceProtocols.cs
// Restrict requests to the known receiver and HID collection for each format.
static class UsbDeviceBattery
{
    const string RazerId="vid_1532&pid_009c", LogitechId="vid_046d&pid_c547", KeyboardId="vid_3554&pid_fa09";
    const uint AccessReadWrite=0xC0000000, Overlapped=0x40000000;
    const uint ReadInput=0, WriteOutput=1, SetFeature=0xB0191, GetFeature=0xB0192;
    static Guid hidGuid=new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");

    public static List<DeviceBatteryRow> Read() {
        var rows=new List<DeviceBatteryRow>();
        var paths=Paths();
        Add(rows,paths,RazerId,"Razer DeathAdder V2 X HyperSpeed",ReadRazer);
        Add(rows,paths,LogitechId,"Logitech LIGHTSPEED 接收器",ReadLogitech);
        Add(rows,paths,KeyboardId,"2.4G 无线键盘",ReadKeyboard);
        return rows;
    }

    static void Add(List<DeviceBatteryRow> rows,string[] paths,string id,string name,Func<string,DeviceBatteryRow> read) {
        bool present=false;
        foreach(string path in paths) {
            if(path.IndexOf(id,StringComparison.OrdinalIgnoreCase)<0)continue;
            present=true;
            var row=read(path);
            if(row==null)continue;
            row.connection="USB 接收器";
            rows.Add(row);
            return;
        }
        if(present)rows.Add(new DeviceBatteryRow{name=name,connection="USB 接收器"});
    }

    static DeviceBatteryRow ReadRazer(string path) {
        if(path.IndexOf("&mi_",StringComparison.OrdinalIgnoreCase)>=0 &&
            path.IndexOf("&mi_00",StringComparison.OrdinalIgnoreCase)<0)return null;
        using(var device=Open(path,0)) {
            var caps=Caps(device);
            if(caps==null || caps[4]<91 || caps[4]>512)return null;
            var request=new byte[caps[4]];
            request[2]=0x1F; request[6]=2; request[7]=7; request[8]=0x80;
            request[89]=Xor(request);
            for(int attempt=0;attempt<3;attempt++) {
                if(!Report(device,request,SetFeature,350))return null;
                Thread.Sleep(31);
                var reply=new byte[request.Length];
                if(!Report(device,reply,GetFeature,350))return null;
                if(reply[7]!=7 || reply[8]!=0x80 || Xor(reply)!=reply[89])continue;
                if(reply[1]==2)return new DeviceBatteryRow{name="Razer DeathAdder V2 X HyperSpeed",level=reply[10]*100/255,kind="mouse"};
                if(reply[1]!=1 && reply[1]!=4)return null;
            }
        }
        return null;
    }

    static byte Xor(byte[] frame) {
        byte sum=0;
        for(int i=3;i<89;i++)sum^=frame[i];
        return sum;
    }

    static DeviceBatteryRow ReadKeyboard(string path) {
        using(var device=Open(path,AccessReadWrite)) {
            var caps=Caps(device);
            if(caps==null || caps[0]!=2 || caps[1]!=0xFF02 || caps[2]!=20 || caps[3]!=20)return null;
            var request=new byte[20];
            request[0]=0x13; request[1]=5; request[2]=1; request[19]=Sum(request);
            int? level=null;
            string name=null;
            for(int attempt=0;attempt<3;attempt++) {
                if(!Report(device,request,WriteOutput,350))break;
                var elapsed=Stopwatch.StartNew();
                for(int left=500;left>0;left=500-(int)elapsed.ElapsedMilliseconds) {
                    var reply=new byte[20];
                    if(!Report(device,reply,ReadInput,left))break;
                    if(reply[0]!=0x13 || reply[2]!=1 || reply[3]!=0 || Sum(reply)!=reply[19])continue;
                    // The receiver can return its paired model before or after the battery report.
                    if(reply[1]==5 && reply[4]==0x0A && reply[5]==3 && reply[6]==0 && reply[7]==0 &&
                        reply[8]==0 && reply[9]==1 && reply[10]==0xDF)name="迈从 K99 V2";
                    int index=reply[1]==0x0A && reply[4]==4 && reply[5]==5?6:reply[1]==0x4A && reply[4]==2?5:-1;
                    if(index>=0 && reply[index]<=100)level=reply[index];
                    if(level.HasValue && name!=null)break;
                }
                if(level.HasValue)return new DeviceBatteryRow{name=name??"2.4G 无线键盘",level=level,kind="keyboard"};
            }
        }
        return null;
    }

    static byte Sum(byte[] frame) {
        int total=0;
        for(int i=0;i<19;i++)total+=frame[i];
        return (byte)total;
    }

    static DeviceBatteryRow ReadLogitech(string path) {
        using(var device=Open(path,AccessReadWrite)) {
            var caps=Caps(device);
            if(caps==null || caps[0]!=2 || caps[1]!=0xFF00 || caps[2]<20 || caps[2]>64 || caps[3]<20 || caps[3]>64)return null;
            var feature=LogitechCall(device,caps,0,0,0x10,4);
            byte[] battery=null;
            if(feature!=null && feature[4]!=0) {
                var capability=LogitechCall(device,caps,feature[4],0);
                if(capability!=null && (capability[5]&2)!=0)battery=LogitechCall(device,caps,feature[4],1);
            }
            int? level=battery==null || battery[4]>100?null:(int?)battery[4];
            if(!level.HasValue) {
                feature=LogitechCall(device,caps,0,0,0x10,0);
                if(feature!=null && feature[4]!=0) {
                    var status=LogitechCall(device,caps,feature[4],0);
                    if(status!=null) {
                        if(status[6]==3)level=100;
                        else if(status[4]>0 && status[4]<=100)level=status[4];
                    }
                }
            }
            if(!level.HasValue)return null;
            string name="Logitech LIGHTSPEED";
            feature=LogitechCall(device,caps,0,0,0,5);
            if(feature!=null && feature[4]!=0) {
                byte id=feature[4];
                var length=LogitechCall(device,caps,id,0);
                if(length!=null && length[4]>0 && length[4]<=64) {
                    var bytes=new List<byte>();
                    while(bytes.Count<length[4]) {
                        var chunk=LogitechCall(device,caps,id,1,(byte)bytes.Count);
                        if(chunk==null || chunk[0]!=0x11)break;
                        for(int i=4;i<20 && bytes.Count<length[4];i++)bytes.Add(chunk[i]);
                    }
                    if(bytes.Count==length[4])name="Logitech "+Encoding.UTF8.GetString(bytes.ToArray()).Trim('\0',' ');
                }
            }
            return new DeviceBatteryRow{name=name,level=level};
        }
    }

    static byte[] LogitechCall(SafeFileHandle device,ushort[] caps,byte feature,int function,params byte[] parameters) {
        var request=new byte[caps[3]];
        request[0]=0x11; request[1]=1; request[2]=feature; request[3]=(byte)(function*16+0x0E);
        Array.Copy(parameters,0,request,4,parameters.Length);
        if(!Report(device,request,WriteOutput,400))return null;
        var elapsed=Stopwatch.StartNew();
        for(int left=450;left>0;left=450-(int)elapsed.ElapsedMilliseconds) {
            var reply=new byte[caps[2]];
            if(!Report(device,reply,ReadInput,left))return null;
            if((reply[0]!=0x11 && reply[0]!=0x10) || reply[1]!=1)continue;
            if(reply[2]==feature && reply[3]==request[3])return reply;
            if((reply[2]==0xFF || reply[2]==0x8F) && reply[3]==feature && reply[4]==request[3])return null;
        }
        return null;
    }

    static string[] Paths() {
        uint size;
        if(CM_Get_Device_Interface_List_Size(out size,ref hidGuid,IntPtr.Zero,0)!=0 || size<2)return new string[0];
        var buffer=new char[size];
        if(CM_Get_Device_Interface_List(ref hidGuid,IntPtr.Zero,buffer,size,0)!=0)return new string[0];
        return new string(buffer).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
    }

    static SafeFileHandle Open(string path,uint access) {
        return CreateFile(path,access,3,IntPtr.Zero,3,Overlapped,IntPtr.Zero);
    }

    static ushort[] Caps(SafeFileHandle device) {
        IntPtr data;
        if(device.IsInvalid || !HidD_GetPreparsedData(device,out data))return null;
        try {
            var caps=new ushort[32];
            return HidP_GetCaps(data,caps)==0x00110000?caps:null;
        } finally {HidD_FreePreparsedData(data);}
    }

    // Each report has its own overlapped buffers and a deadline. A timed-out driver
    // still owns those buffers until Windows signals completion after cancellation.
    static bool Report(SafeFileHandle device,byte[] report,uint command,int timeout) {
        var ready=new ManualResetEvent(false);
        int eventOffset=IntPtr.Size*2+8;
        var operation=Marshal.AllocHGlobal(eventOffset+IntPtr.Size);
        var data=Marshal.AllocHGlobal(report.Length);
        Action release=()=> {Marshal.FreeHGlobal(operation);Marshal.FreeHGlobal(data);ready.Dispose();};
        bool deferred=false;
        try {
            for(int i=0;i<eventOffset;i++)Marshal.WriteByte(operation,i,0);
            Marshal.WriteIntPtr(operation,eventOffset,ready.SafeWaitHandle.DangerousGetHandle());
            Marshal.Copy(report,0,data,report.Length);
            bool started=command==ReadInput?ReadFile(device,data,report.Length,IntPtr.Zero,operation):
                command==WriteOutput?WriteFile(device,data,report.Length,IntPtr.Zero,operation):
                DeviceIoControl(device,command,data,report.Length,data,report.Length,IntPtr.Zero,operation);
            if(!started) {
                if(Marshal.GetLastWin32Error()!=997)return false;
                if(!ready.WaitOne(timeout)) {
                    CancelIoEx(device,operation);
                    if(!ready.WaitOne(200)) {
                        ThreadPool.RegisterWaitForSingleObject(ready,(state,timedOut)=>release(),null,Timeout.Infinite,true);
                        deferred=true;
                    }
                    return false;
                }
            }
            int transferred;
            if(!GetOverlappedResult(device,operation,out transferred,false))return false;
            if(command==ReadInput || command==GetFeature)Marshal.Copy(data,report,0,report.Length);
            return command!=ReadInput || transferred>0;
        } finally {if(!deferred)release();}
    }

    [DllImport("cfgmgr32.dll",EntryPoint="CM_Get_Device_Interface_List_SizeW")]
    static extern int CM_Get_Device_Interface_List_Size(out uint length,ref Guid guid,IntPtr device,uint flags);
    [DllImport("cfgmgr32.dll",EntryPoint="CM_Get_Device_Interface_ListW",CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List(ref Guid guid,IntPtr device,[Out] char[] buffer,uint length,uint flags);
    [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetPreparsedData(SafeFileHandle file,out IntPtr data);
    [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")]
    static extern int HidP_GetCaps(IntPtr data,[Out] ushort[] caps);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool ReadFile(SafeFileHandle file,IntPtr data,int length,IntPtr transferred,IntPtr operation);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool WriteFile(SafeFileHandle file,IntPtr data,int length,IntPtr transferred,IntPtr operation);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle file,uint code,IntPtr input,int inputLength,IntPtr output,int outputLength,IntPtr transferred,IntPtr operation);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetOverlappedResult(SafeFileHandle file,IntPtr operation,out int transferred,bool wait);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool CancelIoEx(SafeFileHandle file,IntPtr operation);
}
