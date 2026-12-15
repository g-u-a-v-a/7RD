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
   public double Peak;
   public void Add(string name,double percentage){
    int index=name.IndexOf("_luid_",StringComparison.OrdinalIgnoreCase);
    if(index<0||Double.IsNaN(percentage)||Double.IsInfinity(percentage)||percentage<0)throw new InvalidDataException();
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
  public static Engines Sample(CancellationToken token){
   IntPtr query,counter;
   Check(PdhOpenQuery(null,IntPtr.Zero,out query));
   try{
    Check(PdhAddEnglishCounter(query,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out counter));
    Check(PdhCollectQueryData(query));
    if(token.WaitHandle.WaitOne(1000))token.ThrowIfCancellationRequested();
    Check(PdhCollectQueryData(query));
    const uint format=0x200; // PDH_FMT_DOUBLE
    uint bytes=0,count;
    uint status=PdhGetFormattedCounterArray(counter,format,ref bytes,out count,IntPtr.Zero);
    if(status!=0x800007d2||bytes==0||bytes>16*1024*1024)throw new IOException("PDH size "+status.ToString("X8"));
    IntPtr array=Marshal.AllocHGlobal((int)bytes);
    try{
     Check(PdhGetFormattedCounterArray(counter,format,ref bytes,out count,array));
     int size=Marshal.SizeOf(typeof(Item));
     if(count==0||count>bytes/size)throw new InvalidDataException();
     var engines=new Engines();
     for(int i=0;i<count;i++){
      var item=(Item)Marshal.PtrToStructure(IntPtr.Add(array,i*size),typeof(Item));
      if(item.Status>1)throw new IOException("PDH item "+item.Status.ToString("X8"));
      engines.Add(Marshal.PtrToStringUni(item.Name),item.Value);
     }
     return engines;
    }finally{Marshal.FreeHGlobal(array);}
   }finally{PdhCloseQuery(query);}
  }
 }
}
