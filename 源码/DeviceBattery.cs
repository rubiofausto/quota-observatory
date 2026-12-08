using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

sealed class DeviceBatteryRow
{
    public string name { get; set; }
    public int? level { get; set; }
    public string connection { get; set; }
    public string kind { get; set; }
}

static class DeviceBattery
{
    const string BatteryKey="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string ConnectedKey="System.Devices.Aep.IsConnected";
    const string AddressKey="System.Devices.Aep.DeviceAddress";
    static readonly Regex NodeAddress=new Regex(@"(?:DEV_|BLUETOOTHDEVICE_)([0-9A-F]{12})(?![0-9A-F])",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    static readonly object ReadLock=new object();
    static Task<List<DeviceBatteryRow>> pendingRead;

    public static Task<List<DeviceBatteryRow>> Read() {
        lock(ReadLock) {
            if(pendingRead==null || pendingRead.IsCompleted)pendingRead=ReadConnected();
            return pendingRead;
        }
    }

    static async Task<List<DeviceBatteryRow>> ReadConnected() {
        var rows=await Task.WhenAll(ReadBluetooth(),Task.Run((Func<List<DeviceBatteryRow>>)UsbDeviceBattery.Read));
        rows[0].AddRange(rows[1]);
        rows[0].Sort((a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.name,b.name));
        return rows[0];
    }

    static async Task<List<DeviceBatteryRow>> ReadBluetooth() {
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8))) {
            var endpointProperties=new[]{ConnectedKey,AddressKey};
            var classic=Find(BluetoothDevice.GetDeviceSelectorFromPairingState(true),endpointProperties,
                DeviceInformationKind.AssociationEndpoint,timeout.Token);
            var lowEnergy=Find(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),endpointProperties,
                DeviceInformationKind.AssociationEndpoint,timeout.Token);
            var nodes=Find("System.Devices.DeviceInstanceId:~<\"BTH\"",new[]{BatteryKey},
                DeviceInformationKind.Device,timeout.Token);
            await Task.WhenAll(classic,lowEnergy,nodes);

            var levels=new Dictionary<string,int?>(StringComparer.OrdinalIgnoreCase);
            foreach(var node in nodes.Result) {
                string address=AddressFromNode(node.Id);
                object value;
                if(address==null || !node.Properties.TryGetValue(BatteryKey,out value))continue;
                int? level=ReadLevel(value);
                if(level.HasValue)levels[address]=level;
            }

            var rows=new List<DeviceBatteryRow>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddConnected(rows,seen,classic.Result,levels);
            AddConnected(rows,seen,lowEnergy.Result,levels);
            return rows;
        }
    }

    static async Task<DeviceInformationCollection> Find(string selector,string[] properties,DeviceInformationKind kind,CancellationToken token) {
        var operation=DeviceInformation.FindAllAsync(selector,properties,kind);
        var result=new TaskCompletionSource<DeviceInformationCollection>();
        operation.Completed=(completed,status)=> {
            try {result.TrySetResult(completed.GetResults());}
            catch(Exception error) {result.TrySetException(error);}
        };
        using(token.Register(()=>result.TrySetCanceled()))return await result.Task;
    }

    static void AddConnected(List<DeviceBatteryRow> rows,HashSet<string> seen,DeviceInformationCollection endpoints,
        Dictionary<string,int?> levels) {
        foreach(var endpoint in endpoints) {
            object connected, rawAddress;
            if(!endpoint.Properties.TryGetValue(ConnectedKey,out connected) || !Equals(connected,true))continue;
            endpoint.Properties.TryGetValue(AddressKey,out rawAddress);
            string address=(rawAddress as string ?? "").Replace(":","").Replace("-","");
            int? level;
            if(!seen.Add(address.Length==12?address:endpoint.Id))continue;
            levels.TryGetValue(address,out level);
            rows.Add(new DeviceBatteryRow{name=String.IsNullOrWhiteSpace(endpoint.Name)?"蓝牙设备":endpoint.Name,level=level,connection="蓝牙"});
        }
    }

    internal static string AddressFromNode(string id) {
        var match=NodeAddress.Match(id);
        return match.Success?match.Groups[1].Value:null;
    }

    internal static int? ReadLevel(object value) {
        if(!(value is byte || value is ushort || value is uint || value is int))return null;
        long level=Convert.ToInt64(value);
        return level>=0 && level<=100?(int?)level:null;
    }
}
