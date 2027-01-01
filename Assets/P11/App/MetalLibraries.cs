#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// WarmUpProgressively still calls Metal's library compiler and specializes
// functions synchronously. Prime that device cache off the main thread. The
// libraries are disposable hints, never bound for drawing or saved to disk.
internal static class MetalLibraries
{
    internal static async Task Prepare()
    {
        string path = Path.Combine(Application.streamingAssetsPath, "P11/stadium.msl.gz");
        if (!File.Exists(path)) return;
        try
        {
            await Task.Run(() => Warm(path));
        }
        catch (Exception e)
        {
            // Always continue to Unity's complete graphics state collection.
            Debug.LogWarning($"[p11] Skipping Metal cache preparation: {e.GetBaseException().Message}");
        }
    }

    static void Warm(string path)
    {
        string[] sources;
        using (var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress))
        using (var reader = new StreamReader(stream))
            sources = reader.ReadToEnd().Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);

        var device = MTLCreateSystemDefaultDevice();
        if (device == IntPtr.Zero) return;
        try
        {
            // Leave CPU time for the loading screen and stadium construction.
            int workers = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);
            // Dequeue one at a time. Range partitioning puts both expensive
            // Serrano passes on one worker when sources are sorted by size.
            int next = -1;
            Parallel.For(0, workers, _ =>
            {
                int i;
                while ((i = Interlocked.Increment(ref next)) < sources.Length)
                    Compile(device, sources[i]);
            });
        }
        finally { Release(device); }
    }

    static void Compile(IntPtr device, string source)
    {
        var pool = New("NSAutoreleasePool");
        IntPtr options = IntPtr.Zero, library = IntPtr.Zero;
        try
        {
            options = New("MTLCompileOptions");
            // Unity 6000.6's macOS vertex/fragment compiler settings. A
            // different backend or cache key simply misses this optimization.
            var zero = Number(objc_getClass("NSNumber"), Sel("numberWithInt:"), 0);
            var one = Number(objc_getClass("NSNumber"), Sel("numberWithInt:"), 1);
            var keys = new[] { Text("MSL_HULL_SHADER"), Text("MSL_PRE_HULL_VERTEX_SHADER"),
                Text("UNITY_SUPPORT_INDIRECT_BUFFERS"), Text("UNITY_SUPPORT_LOD_QUERY") };
            var macros = Dictionary(objc_getClass("NSDictionary"), Sel("dictionaryWithObjects:forKeys:count:"),
                new[] { zero, zero, one, one }, keys, 4);
            SetObject(options, Sel("setPreprocessorMacros:"), macros);
            SetBool(options, Sel("setPreserveInvariance:"), 1);
            library = Create(device, Sel("newLibraryWithSource:options:error:"), Text(source), options, out _);
            if (library != IntPtr.Zero && source.Contains("rp_output_remap_mask [[ function_constant(1) ]]"))
                Specialize(library);
        }
        finally
        {
            Release(library);
            Release(options);
            SendVoid(pool, Sel("drain"));
        }
    }

    static void Specialize(IntPtr library)
    {
        var constants = New("MTLFunctionConstantValues");
        try
        {
            const ulong MTLDataTypeUInt = 33;
            uint identity = 0x76543210; // Four bits per render target, in order.
            SetConstant(constants, Sel("setConstantValue:type:atIndex:"), ref identity, MTLDataTypeUInt, 1);
            var function = Create(library, Sel("newFunctionWithName:constantValues:error:"),
                Text("xlatMtlMain"), constants, out _);
            Release(function);
        }
        finally { Release(constants); }
    }

    static IntPtr New(string name) => Send(objc_getClass(name), Sel("new"));
    static IntPtr Text(string s) => FromString(objc_getClass("NSString"), Sel("stringWithUTF8String:"), s);
    static void Release(IntPtr obj) => SendVoid(obj, Sel("release"));

    const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport("/System/Library/Frameworks/Metal.framework/Metal")] static extern IntPtr MTLCreateSystemDefaultDevice();
    [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC, EntryPoint = "sel_registerName")] static extern IntPtr Sel(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendVoid(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetBool(IntPtr obj, IntPtr sel, byte value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetObject(IntPtr obj, IntPtr sel, IntPtr value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr FromString(IntPtr cls, IntPtr sel, string value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Number(IntPtr cls, IntPtr sel, int value);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Dictionary(IntPtr cls, IntPtr sel, IntPtr[] values, IntPtr[] keys, ulong count);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Create(IntPtr obj, IntPtr sel, IntPtr text, IntPtr options, out IntPtr error);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetConstant(IntPtr obj, IntPtr sel, ref uint value, ulong type, ulong index);
}
#endif
