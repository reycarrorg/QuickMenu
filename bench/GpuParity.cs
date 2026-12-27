// x64, read only. Output contains aggregate counts only. Raw PDH data never leaves memory.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
static class GpuParity {
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQuery(string data,IntPtr context,out IntPtr handle);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query,string path,IntPtr context,out IntPtr handle);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddCounter(IntPtr query,string path,IntPtr context,out IntPtr handle);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter,uint format,ref uint size,out uint count,IntPtr data);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    static void Check(bool value){if(!value)throw new InvalidOperationException("Decoder or coverage mismatch");}
    static double Compare(IntPtr buf,uint count,Dictionary<int,string> aliases) {
        var before=new Before.Sample();var after=new After.Sample();
        before.Row("stale").Share[2]=after.Row("stale").Share[2]=33;
        bool left=Before.GpuSample.Decode(before,aliases,buf,count);
        bool right=After.GpuSample.Decode(after,aliases,buf,count);
        Check(left==right && before.Load[2]==after.Load[2] && before.Engine==after.Engine &&
            before.GpuShares==after.GpuShares && before.Apps.Count==after.Apps.Count);
        foreach(var app in before.Apps)Check(after.Apps.ContainsKey(app.Key) &&
            app.Value.Share[2]==after.Apps[app.Key].Share[2]);
        return left && (aliases==null || after.Apps.Count>1) ? after.Load[2] : -1;
    }
    static void Synthetic(){
        var rng=new Random(1307);
        var aliases=new Dictionary<int,string>();
        for(int i=0;i<128;i++)if(i%7!=0)aliases[i]="app"+(i%20);
        var values=new[]{0d,0d,0d,-0d,1d,2d,1e-9,100d,-1d,double.NaN,double.PositiveInfinity};
        const int n=512, stride=160;
        var data=Marshal.AllocHGlobal(n*(24+stride));
        try{
            for(int t=0;t<1024;t++){
                int count=rng.Next(1,n+1);
                for(int j=0;j<count;j++){
                    int engine=rng.Next(48);
                    string key="pid_"+rng.Next(128)+"_luid_"+(engine%4)+"_eng_"+engine+"_engtype_"+rng.Next(8)+"#"+j;
                    if(j%5==0)key=key.ToUpperInvariant();
                    if(j%19==0)key="pid_bad";
                    var address=IntPtr.Add(data,n*24+j*stride);
                    var chars=(key+"\0").ToCharArray();
                    Check(chars.Length*2<=stride);
                    Marshal.Copy(chars,0,address,chars.Length);
                    Marshal.WriteIntPtr(data,j*24,j%67==0?IntPtr.Zero:address);
                    Marshal.WriteInt32(data,j*24+8,j%23==0?-1:rng.Next(2));
                    double value=t%8==0?0:t%8==1?(j==count-1?45:0):values[rng.Next(values.Length)];
                    Marshal.WriteInt64(data,j*24+16,BitConverter.DoubleToInt64Bits(value));
                }
                Compare(data,(uint)count,aliases);
                Compare(data,(uint)count,null);
            }
        }finally{Marshal.FreeHGlobal(data);}
        Console.WriteLine("Synthetic decoder parity 1024 buffers × apps and totals");
    }
    static int Live(){
        IntPtr query,counter;
        uint status=PdhOpenQuery(null,IntPtr.Zero,out query);
        if(status!=0){Console.WriteLine("Open status {0:X8}",status);return 3;}
        int frames=0,active=0,valid=0,driver=0;
        try{
            const string path=@"\GPU Engine(*)\Utilization Percentage";
            if(PdhAddEnglishCounter(query,path,IntPtr.Zero,out counter)!=0 &&
                PdhAddCounter(query,path,IntPtr.Zero,out counter)!=0)return 3;
            using(var a=new Before.GpuSample())using(var b=new After.GpuSample()){
                for(int i=0;i<10;i++){
                    if(i>0)Thread.Sleep(490);
                    var oldSample=new Before.Sample();var newSample=new After.Sample();
                    a.Fill(oldSample,null);b.Fill(newSample,null);
                    if(oldSample.Load[2]>=0 && newSample.Load[2]>=0 && oldSample.Load[2]<=100 && newSample.Load[2]<=100)valid++;
                    if(oldSample.Engine=="NVIDIA" && newSample.Engine=="NVIDIA")driver++;
                    status=PdhCollectQueryData(query);
                    if(i==0||status!=0)continue;
                    uint bytes=0,count;
                    status=PdhGetFormattedCounterArray(counter,0x8200,ref bytes,out count,IntPtr.Zero);
                    if((status!=0x800007D2 && status!=0)||bytes==0||bytes>32*1024*1024)continue;
                    uint capacity=bytes;
                    var buf=Marshal.AllocHGlobal((int)capacity);
                    try{
                        status=PdhGetFormattedCounterArray(counter,0x8200,ref bytes,out count,buf);
                        if(status!=0||bytes>capacity||count>bytes/24||count==0)continue;
                        var map=new Dictionary<int,string>();
                        for(int j=0;j<(int)count;j++){
                            if((uint)Marshal.ReadInt32(buf,24*j+8)>1)continue;
                            string key=Marshal.PtrToStringUni(Marshal.ReadIntPtr(buf,24*j));
                            if(key==null||!key.StartsWith("pid_",StringComparison.OrdinalIgnoreCase))continue;
                            int stop=key.IndexOf('_',4),id;
                            if(stop>4 && int.TryParse(key.Substring(4,stop-4),out id) && !map.ContainsKey(id))
                                map.Add(id,"app"+map.Count);
                        }
                        if(Compare(buf,count,null)>=0)frames++;
                        if(Compare(buf,count,map)>0)active++;
                    }finally{Marshal.FreeHGlobal(buf);}
                }
            }
        }finally{PdhCloseQuery(query);}
        Console.WriteLine("Live readings 10, both valid {0}, both NVML {1}, PDH matched {2}, active share matches {3}, last status {4:X8}",valid,driver,frames,active,status);
        return frames>=5 && active>0 ? 0 : 3;
    }
    static int Main(){
        try{Check(IntPtr.Size==8);Synthetic();return Live();}
        catch(Exception e){Console.WriteLine("Check failed ({0})",e.GetType().Name);return 1;}
    }
}
