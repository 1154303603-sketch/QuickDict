using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Drawing;
using QuickDict;
static class OptionalTests {
    // Run in a throwaway process directory. No screen capture and no model loading.
    internal static void Run(string[] args){
        var root=Packs.Root;
        Tests.Check(File.Exists(Path.Combine(root,"isolated-test-root")) &&
            !Packs.Names.Any(k=>Packs.Present(root,k)),"isolated empty root");
        Tests.Check(!Packs.Basic.Contains("hy") && !Packs.Basic.Contains("ocr"),"base install excludes optional engines");
        var ct=CancellationToken.None;
        using(var zip=ZipFileOpen("dist/QuickDict-"+Release.Version+"-Windows-x64.zip")){
            var b=Bundle.Read(zip,"base");
            Tests.Check(!b.Index.files.Any(f=>f.path.StartsWith("hy/") || f.path.StartsWith("ocr/") ||
                f.path.Contains("stock/hy") || f.path.Contains("stock/ocr") || f.path.Contains(".gguf")),"portable has no optional payloads");
        }
        using(var zip=ZipFileOpen("dist/Components/hy.qdpkg")){
            var b=Bundle.Read(zip,"hy");
            Tests.Check(b.Index.asset!=null && b.Index.asset.Allowed() && !b.Index.files.Any(f=>f.path.EndsWith(".gguf")),"signed detached model metadata");
        }
        var export=Directory.CreateDirectory(Path.Combine(root,"export")).FullName;
        Packs.Import("dist/Components/ocr.qdpkg",root,"ocr",ct,n=>{});
        Tests.Check(Packs.Ocr && !Packs.Present(root,"runtime"),"standalone OCR");
        if(args.Length>1){
            foreach(var name in new[]{"word","wrap","zh-question","mixed-dark"}){
                using(var image=new Bitmap(Path.Combine(args[1],name+".png"))){
                    string text=ScreenOcr.Read(image,true,ct);
                    string expected=name=="word"?"true":name=="wrap"?"I am going to visit the library after school today.":
                        name=="zh-question"?"明天会下雨吗？":"双击 Enter 翻译";
                    Tests.Check(text==expected,"OCR "+name+": "+text);
                    if(name=="word")Tests.Check(ScreenOcr.Read(image,false,ct)=="true","Windows OCR");
                }
            }
        }
        Packs.Export(root,export,"ocr",ct);
        Packs.Remove(root,"ocr");
        Tests.Check(!Packs.Ocr,"uninstall");
        Packs.Import(Path.Combine(export,"ocr.qdpkg"),root,"ocr",ct,n=>{});
        Tests.Check(Packs.Ocr,"round trip");
        Packs.Remove(root,"ocr");
        Console.WriteLine("OPTIONAL PASS");
    }
    static ZipArchive ZipFileOpen(string path){return new ZipArchive(File.OpenRead(path),ZipArchiveMode.Read);}
}
