using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WhaleDesk {
 internal static class DiaryGpu {
  // Aggregate processes sharing one physical engine, then select the busiest engine.
  internal sealed class Engines {
   readonly Dictionary<string,double> sums=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
   public int Count;
   public double Peak,Foreground3D;
   internal uint Foreground;
   internal double Vram;
   public void Add(string name,double percentage){
    int index=name.IndexOf("_luid_",StringComparison.OrdinalIgnoreCase);
    if(index<0||Double.IsNaN(percentage)||Double.IsInfinity(percentage)||percentage<0)throw new InvalidDataException();
    if(Foreground!=0&&name.StartsWith("pid_"+Foreground+"_",StringComparison.OrdinalIgnoreCase)&&
       name.IndexOf("_engtype_3D",StringComparison.OrdinalIgnoreCase)>=0)
     Foreground3D=Math.Max(Foreground3D,Math.Min(100,percentage));
    string key=name.Substring(index);
    double value;
    sums.TryGetValue(key,out value);
    sums[key]=value+percentage;
    Peak=Math.Min(100,Math.Max(Peak,sums[key]));
    Count++;
   }
  }

  [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQuery(string source,IntPtr data,out IntPtr query);
  [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query,string path,IntPtr data,out IntPtr counter);
  [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
  [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter,uint format,ref uint bytes,out uint count,IntPtr buffer);
  [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
  [StructLayout(LayoutKind.Sequential)] struct Item {public IntPtr Name;public uint Status;public double Value;}
  static void Check(uint status){if(status!=0)throw new IOException("PDH "+status.ToString("X8"));}
  // IDXGIFactory / IDXGIAdapter, in COM vtable order following IUnknown.
  [ComImport,Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface Factory {
   void SetPrivateData();void SetPrivateDataInterface();void GetPrivateData();void GetParent();
   [PreserveSig]int EnumAdapters(uint index,out Adapter adapter);
  }
  [ComImport,Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface Adapter {
   void SetPrivateData();void SetPrivateDataInterface();void GetPrivateData();void GetParent();void EnumOutputs();
   void GetDesc(out Description value);
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct Description {
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;
   public uint Vendor,Device,Subsystem,Revision;
   public UIntPtr Dedicated,SystemMemory,Shared;
   public uint Low,High;
  }
  [DllImport("dxgi.dll",ExactSpelling=true)]
  static extern int CreateDXGIFactory(ref Guid id,out Factory factory);
  static Dictionary<string,ulong> Capacities(){
   Factory factory;
   var id=typeof(Factory).GUID;
   Marshal.ThrowExceptionForHR(CreateDXGIFactory(ref id,out factory));
   var result=new Dictionary<string,ulong>(StringComparer.OrdinalIgnoreCase);
   try{
    for(uint i=0;;i++){
     Adapter adapter;
     int hr=factory.EnumAdapters(i,out adapter);
     if(hr==unchecked((int)0x887A0002))break;
     Marshal.ThrowExceptionForHR(hr);
     try{
      Description desc;adapter.GetDesc(out desc);
      result.Add(String.Format("luid_0x{0:x8}_0x{1:x8}",desc.High,desc.Low),desc.Dedicated.ToUInt64());
     }finally{Marshal.ReleaseComObject(adapter);}
    }
   }finally{Marshal.ReleaseComObject(factory);}
   if(result.Count==0)throw new IOException();
   return result;
  }
  internal static double Pressure(Dictionary<string,ulong> capacity,Dictionary<string,double> used){
   double peak=0;
   foreach(var pair in capacity){
    double bytes;
    if(!used.TryGetValue(pair.Key,out bytes)||!(bytes>=0)||Double.IsInfinity(bytes))throw new IOException();
    // UMA adapters with a small firmware carve-out rely on the RAM guard.
    if(pair.Value>=1073741824UL)peak=Math.Max(peak,Math.Min(100,100*bytes/pair.Value));
   }
   if(used.Count!=capacity.Count||capacity.Count==0)throw new IOException();
   return peak;
  }
  public static Engines Sample(CancellationToken token,uint foreground=0,bool includeMemory=false){
   IntPtr query,counter,memory=IntPtr.Zero;
   Check(PdhOpenQuery(null,IntPtr.Zero,out query));
   try{
    Check(PdhAddEnglishCounter(query,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out counter));
    if(includeMemory||foreground!=0)Check(PdhAddEnglishCounter(query,@"\GPU Adapter Memory(*)\Dedicated Usage",IntPtr.Zero,out memory));
    Check(PdhCollectQueryData(query));
    if(token.WaitHandle.WaitOne(1000))token.ThrowIfCancellationRequested();
    Check(PdhCollectQueryData(query));
    var engines=new Engines{Foreground=foreground};
    Read(counter,engines.Add);
    if(includeMemory||foreground!=0){
     var used=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
     Read(memory,(name,value)=>{
      int end=name.IndexOf("_phys_",StringComparison.OrdinalIgnoreCase);
      if(end<0)throw new IOException();
      used.Add(name.Substring(0,end),value);
     });
     engines.Vram=Pressure(Capacities(),used);
    }
    return engines;
   }finally{PdhCloseQuery(query);}
  }
  static void Read(IntPtr counter,Action<string,double> add){
    const uint format=0x200; // PDH_FMT_DOUBLE
    uint bytes=0,count;
    uint status=PdhGetFormattedCounterArray(counter,format,ref bytes,out count,IntPtr.Zero);
    if(status!=0x800007d2||bytes==0||bytes>16*1024*1024)throw new IOException("PDH size "+status.ToString("X8"));
    IntPtr array=Marshal.AllocHGlobal((int)bytes);
    try{
     Check(PdhGetFormattedCounterArray(counter,format,ref bytes,out count,array));
     int size=Marshal.SizeOf(typeof(Item));
     if(count==0||count>bytes/size)throw new InvalidDataException();
     for(int i=0;i<count;i++){
      var item=(Item)Marshal.PtrToStructure(IntPtr.Add(array,i*size),typeof(Item));
      if(item.Status>1)throw new IOException("PDH item "+item.Status.ToString("X8"));
      add(Marshal.PtrToStringUni(item.Name),item.Value);
     }
    }finally{Marshal.FreeHGlobal(array);}
  }
 }
}
