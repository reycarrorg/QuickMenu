// Synthetic x64 PDH_FMT_COUNTERVALUE_ITEM_W replay. No PDH, NVML or UI calls.
// Timer covers FromWindows decoding / aggregation with prebuilt buffers,
// excluding real PDH collection, native allocation and fixture preparation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickMenu {
    internal sealed partial class GpuSample {
        struct Row {
            internal string Key;
            internal double Value;
            internal uint Status;
            internal Row(string key,double value,uint status=0){Key=key;Value=value;Status=status;}
        }
        static IntPtr memory;
        static uint length,reportedCount;
        static int fail,borrowed;
        static readonly Dictionary<int,string> Apps=new Dictionary<int,string>();
        static readonly string[] Labels={"3D","Copy","VideoDecode","Compute","Copy","3D","VideoEncode","Compute"};

        static void Check(bool ok){if(!ok)throw new InvalidOperationException("Fixture or output mismatch");}
        static IntPtr Borrow(int n){
            Check(n==length && borrowed==0);
            borrowed++;return memory;
        }
        static void Release(IntPtr p){Check(p==memory && borrowed==1);borrowed--;}
        static uint PdhOpenQuery(string s,IntPtr x,out IntPtr q){q=new IntPtr(1);return 0;}
        static uint PdhAddEnglishCounter(IntPtr q,string s,IntPtr x,out IntPtr c){c=new IntPtr(2);return 0;}
        static uint PdhAddCounter(IntPtr q,string s,IntPtr x,out IntPtr c){throw new InvalidOperationException();}
        static uint PdhCollectQueryData(IntPtr q){return fail==1?1u:0u;}
        static uint PdhGetFormattedCounterArray(IntPtr c,uint format,ref uint size,out uint count,IntPtr data){
            Check(format==0x8200 && c.ToInt64()==2);
            size=length;count=reportedCount;
            if(data==IntPtr.Zero){
                if(fail==2)return 1;
                if(fail==3)size=0;
                if(fail==4)size=32*1024*1024+1;
                return 0x800007D2;
            }
            Check(data==memory);
            if(fail==5)return 1;
            if(fail==6)count=size/24+1;
            return 0;
        }
        static uint PdhCloseQuery(IntPtr q){return 0;}
        static void Prepare(Row[] rows){
            Check(borrowed==0);
            if(memory!=IntPtr.Zero){Marshal.FreeHGlobal(memory);memory=IntPtr.Zero;}
            int off=24*rows.Length;
            length=(uint)(off+rows.Sum(x=>x.Key==null?0:2*(x.Key.Length+1)));
            memory=Marshal.AllocHGlobal((int)length);
            reportedCount=(uint)rows.Length;
            for(int i=0;i<rows.Length;i++){
                Row r=rows[i];
                IntPtr address=IntPtr.Zero;
                if(r.Key!=null){
                    address=IntPtr.Add(memory,off);
                    char[] str=(r.Key+"\0").ToCharArray();
                    Marshal.Copy(str,0,address,str.Length);
                    off+=str.Length*2;
                }
                Marshal.WriteIntPtr(memory,24*i,address);
                Marshal.WriteInt32(memory,24*i+8,(int)r.Status);
                Marshal.WriteInt64(memory,24*i+16,BitConverter.DoubleToInt64Bits(r.Value));
            }
            Check(off==length);
        }
        static Sample Seed(){
            var s=new Sample();s.Row("App0").Share[2]=99;s.Row("Missing").Share[2]=33;
            return s;
        }
        static void Compare(Sample got,Sample expected){
            Check(borrowed==0 && got.GpuShares==expected.GpuShares && got.Engine==expected.Engine &&
                got.Load[2]==expected.Load[2] && got.Apps.Count==expected.Apps.Count);
            foreach(var x in expected.Apps)Check(got.Apps[x.Key].Share[2]==x.Value.Share[2]);
        }
        static bool Reference(Row[] rows,Dictionary<int,string> apps,Sample s){
            var engines=new Dictionary<string,Engine>(StringComparer.OrdinalIgnoreCase);
            foreach(Row row in rows)if(row.Status==0||row.Status==1)Add(engines,row.Key,row.Value,apps!=null);
            return Assign(s,apps,engines.Values);
        }
        static string Key(int p,int e){
            return "pid_"+(1000+p)+"_luid_0x00000000_0x0000"+(e<4?"1234":"1235")+
                "_phys_0_eng_"+(e%4)+"_engtype_"+Labels[e];
        }
        void Test(){
            Prepare(new[]{new Row(Key(0,1),4)});
            Check(!FromWindows(Seed(),Apps));
            Check(FromWindows(Seed(),Apps));
            for(fail=1;fail<=6;fail++){
                var s=Seed();
                Check(!FromWindows(s,Apps));Compare(s,Seed());
                int restore=fail;fail=0;
                if(restore==1)Check(!FromWindows(s,Apps));
                Check(FromWindows(s,Apps) && s.Load[2]==4);fail=restore;
            }
            fail=0;
            var random=new Random(582);
            var tests=new List<Row[]> {
                new[]{new Row(null,0),new Row("x",0),new Row("pid_",0),new Row("pid_2147483648_x_engtype_3D",0)},
                new[]{new Row(Key(1,2),0),new Row(Key(1,0),0),new Row(Key(1,0),5),new Row(Key(1,2),5)},
                new[]{new Row(Key(1,4),0),new Row(Key(1,2),0),new Row(Key(1,0),0),new Row(Key(1,0),5),new Row(Key(1,2),5)},
                new[]{new Row(Key(1,4),0),new Row(Key(1,2),0),new Row(Key(1,4),5),new Row(Key(1,2).Replace("VideoDecode","LaterLabel"),9)},
                new[]{new Row(Key(1,2),0),new Row(Key(1,0),0),new Row(Key(1,0),5),new Row(Key(1,2).Replace("VideoDecode","FirstNameWins"),8)},
                new[]{new Row("bad",0),new Row(Key(0,2),0),new Row(Key(0,0),0),new Row(Key(0,3),-0.0)},
                new[]{new Row(Key(0,3),double.NaN),new Row(Key(1,0),50,2),new Row(Key(0,0),-1),new Row(Key(1,3),0,1)}
            };
            for(int i=0;i<96;i++){
                Row[] test=new Row[1+random.Next(200)];
                for(int j=0;j<test.Length;j++){
                    string key=Key(random.Next(36),random.Next(8));
                    if(j%7==0)key=key.ToUpperInvariant()+"#2";
                    if(j%13==0)key="bad";if(j%31==0)key=null;
                    var values=new[]{0d,0d,-0d,1.5,100,1e-10,double.NaN,double.PositiveInfinity,-1d};
                    test[j]=new Row(key,i%5==0?0:values[random.Next(values.Length)],(uint)random.Next(3));
                }
                tests.Add(test);
            }
            foreach(var test in tests){
                Prepare(test);
                foreach(var apps in new[]{Apps,null}){
                    var s=Seed();var expected=Seed();
                    Check(FromWindows(s,apps)==Reference(test,apps,expected));
                    Compare(s,expected);
                }
            }
        }
        void Bench(string mode,int n,bool byApp){
            var rows=new Row[n];
            for(int i=0;i<n;i++){
                int p=i/8,e=i%8;
                bool active=(mode=="dense_late" && i>0) || mode=="dense" || (mode=="sparse" && (p*17+e*11)%53==0) || (mode=="last" && i==n-1);
                rows[i]=new Row(Key(p,e),active?.125:0,mode=="stale"?0xc0000bc6u:(uint)(i%2));
                if((mode=="last_new" || mode=="dense_late") && i==n-1)
                    rows[i]=new Row(Key(p,e).Replace("_phys_0","_phys_1"),99);
            }
            Prepare(rows);
            var apps=byApp?Apps:null;
            var expected=Seed();
            bool valid=Reference(rows,apps,expected);
            var s=Seed();
            for(int i=0;i<10;i++)Check(FromWindows(s,apps)==valid);
            Compare(s,expected);
            int count=n>10000?12:n>1000?64:140;
            var times=new double[count];
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            long before=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for(int i=0;i<count;i++){
                long start=Stopwatch.GetTimestamp();
                Check(FromWindows(s,apps)==valid);
                times[i]=(Stopwatch.GetTimestamp()-start)*1e6/Stopwatch.Frequency;
            }
            long bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-before;
            Compare(s,expected);
            Array.Sort(times);
            Console.WriteLine("{0},{1},{2},{3},{4:F3},{5:F3},{6}",mode,byApp?"apps":"total",n,count,times[count/2-1],
                times[(int)Math.Ceiling(.95*count)-1],bytes/count);
        }
        static int Main(){
            Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
            AppDomain.MonitoringIsEnabled=true;
            for(int p=0;p<4096;p++)if(p%17!=0)Apps[1000+p]="App"+(p%32);
            using(var gpu=new GpuSample())try{
                gpu.Test();
                Console.WriteLine("scenario,scope,rows,iterations,p50_us,p95_us,allocated_B_op");
                foreach(int n in new[]{512,4096}){
                    foreach(string mode in new[]{"idle","sparse","dense","last","stale"})gpu.Bench(mode,n,true);
                    gpu.Bench("sparse",n,false);
                    if(n==4096){
                        gpu.Bench("last_new",n,true);
                        gpu.Bench("dense_late",n,true);
                    }
                }
                foreach(string mode in new[]{"idle","sparse","dense"})gpu.Bench(mode,32768,true);
            } finally {if(memory!=IntPtr.Zero)Marshal.FreeHGlobal(memory);}
            return 0;
        }
    }
}
