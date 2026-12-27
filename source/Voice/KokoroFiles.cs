using System;
using System.IO;
using System.Net;

using System.Security.Cryptography;
using System.Threading;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace SkyVoice {
    // Download only after the user explicitly requests Kokoro. All inputs are pinned
    // independently of the connection. No package resolution, installers or scripts.
    internal static class KokoroFiles {
        internal sealed class Asset {
            internal readonly string Name,Url,Sha;
            internal readonly int Size;
            internal Asset(string url,int size,string sha) {
                Url=url; Size=size; Sha=sha;
                Name=url.Substring(url.LastIndexOf('/')+1);
            }
        }
        internal static readonly Asset[] All={
            new Asset("https://www.python.org/ftp/python/3.13.17/python-3.13.17-embed-amd64.zip",11441267,"9e35319bffedab8b36ad44d8f377cb4f1733bcec257a0b6d04d94f01486ddb38"),
            new Asset("https://files.pythonhosted.org/packages/64/b4/17d4b0b2a2dc85a6df63d1157e028ed19f90d4cd97c36717afef2bc2f395/attrs-26.1.0-py3-none-any.whl",67548,"c647aa4a12dfbad9333ca4e71fe62ddc36f4e63b2d260a37a8b83d2f043ac309"),
            new Asset("https://files.pythonhosted.org/packages/a4/42/3b121b42b114919ffc6195a81c1c7065a465f62f46477fbdb87a07699e51/cloudpickle-3.1.3-py3-none-any.whl",22399,"1654f4f18e416447210a63c5c25a135d65a292156aa5fa519dfa4baf7726dddb"),
            new Asset("https://files.pythonhosted.org/packages/da/90/022c79d6e5e6f843268c10b84d4a021ee3afba0621d3c176d3ff2024bfc8/dlinfo-2.0.0-py3-none-any.whl",3654,"b32cc18e3ea67c0ca9ca409e5b41eed863bd1363dbc9dd3de90fedf11b61e7bc"),
            new Asset("https://files.pythonhosted.org/packages/9d/ed/a3d872fbad4f3a3f3db0e8c31768ab14e77cd77306de16b8b20b1e1df7ea/espeakng_loader-0.2.4-py3-none-win_amd64.whl",9437292,"41f1e08ac9deda2efd1ea9de0b81dab9f5ae3c4b24284f76533d0a7b1dd7abd7"),
            new Asset("https://files.pythonhosted.org/packages/e6/7f/bcc7654037a71c703a330be75a85a76b0b548c8d0edbfe092a662d268724/flatbuffers-26.12.11-py3-none-any.whl",30962,"d66fbef33012bcb895eed8254f91ced8c3d5ef4ed6019ae3fe96195edd53e6b3"),
            new Asset("https://files.pythonhosted.org/packages/18/53/84099323c2ec4be98d935f63c033ac4151ee83836ca1050ede3b3aadf155/joblib-1.6.0-py3-none-any.whl",306115,"3dbbf9f6e4b592a2357b854608e980fe6390d131d7a82f011a377ef2ebef7aba"),
            new Asset("https://files.pythonhosted.org/packages/9e/a0/fc3306423bdca6d0fecafe849e59a757f521b575eda5ed53c6f59f12c2e7/kokoro_onnx-0.7.0-py3-none-any.whl",27391,"59ccb1cb2dab49eb03865b1b19c1a30a27fc9151c376942caff0929b0b26ec0e"),
            new Asset("https://files.pythonhosted.org/packages/45/74/bb9161943fb65caf24e4bb04c788f5c7815e6cb78ac595e7f46781033c82/numpy-2.5.5-cp313-cp313-win_amd64.whl",12573354,"e0608d1585557b68dcb6a70a41654f7536567960afad79d91752d2863b242b68"),
            new Asset("https://files.pythonhosted.org/packages/6f/ee/a776ccc71ba54de3739c20c7c815d9695c55db1d08e2b3c621452676c23f/onnxruntime-1.32.0-cp313-cp313-win_amd64.whl",16697937,"c7f9aa98036ba2a47aa041a4a8c6d0a1f7bfe1bde44c131dcd15ce334f2f148d"),
            new Asset("https://files.pythonhosted.org/packages/ba/7b/5504f91c9c2733f693d7759e50ede5d27119d4da7e5836c46d3b5ff81d56/packaging-26.4-py3-none-any.whl",140049,"81383611a09c1bc0b08b76e0fd5829d7c6824c65b27a6aee339da133f4233ea2"),
            new Asset("https://files.pythonhosted.org/packages/9b/70/681cea1684270c8d70b4e0fd7f17aaeb4e97fa9fc17b7bc2a6dee6a74e96/phonemizer-3.6.0-py3-none-any.whl",125087,"efb0703d3204f334756cafc9c97390c588446469c69214af4092836ca128cbab"),
            new Asset("https://files.pythonhosted.org/packages/f3/bc/b6e53029e29a62f5c1d0390027f4e05232454fa94a4dc888e99aaa7d78ae/protobuf-7.37.1-py3-none-any.whl",181457,"4bd055200f6efc2ce1a7bdfc73c9849092b2c12b3a3f6be4d39cc1d1c4a7331d"),
            new Asset("https://files.pythonhosted.org/packages/49/d3/b8441a820a491ddfc024b0b0cf0393375b75ea13866d9c66727e54c2fc80/typing_extensions-4.16.0-py3-none-any.whl",45571,"481caa481374e813c1b176ada14e97f1f67a4539ce9cfeb3f350d78d6370c2e8"),
            new Asset("https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/kokoro-v1.0.onnx",325505369,"beb0d1848dee9a49da392cc3df26958d46cfa35d321edf434f52949153f0df3a"),
            new Asset("https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/voices-v1.0.bin",28214398,"bca610b8308e8d99f32e6fe4197e7ec01679264efed0cac9140fe9c29f1fbf7d"),
        };
        internal const int Total=404819850;

        internal static void Verify(Asset file,Stream data) {
            if(data.Length!=file.Size)throw new InvalidDataException("Incomplete download");
            data.Position=0;
            using(var sha=SHA256.Create()){
                string hash=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
                if(!String.Equals(hash,file.Sha,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("File verification failed");
            }
            data.Position=0;
        }
        static void Fetch(Asset file,Stream path,CancellationToken token,Action<int> received) {
            var url=new Uri(file.Url);
            for(int n=0;n<4;n++){
                token.ThrowIfCancellationRequested();
                if(url.Scheme!="https" || !url.IsDefaultPort || url.UserInfo.Length!=0 ||
                  (url.Host!="www.python.org" && url.Host!="files.pythonhosted.org" &&
                   url.Host!="github.com" && url.Host!="release-assets.githubusercontent.com" &&
                   url.Host!="objects.githubusercontent.com"))throw new InvalidDataException("Unapproved download origin");
                var request=(HttpWebRequest)WebRequest.Create(url);
                request.Timeout=45000; request.ReadWriteTimeout=45000;
                request.UserAgent="Skyweave-Voice-Setup/5.1.2";
                request.AllowAutoRedirect=false; request.UseDefaultCredentials=false;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(token.Register(request.Abort))
                using(var response=(HttpWebResponse)request.GetResponse()){
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<=399){
                        string location=response.Headers["Location"];
                        if(String.IsNullOrEmpty(location))break;
                        url=new Uri(url,location);
                        continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK ||
                        (response.ContentLength>=0 && response.ContentLength!=file.Size))
                        throw new InvalidDataException("Unexpected download size");
                    using(var input=response.GetResponseStream()){
                        byte[] buffer=new byte[131072];
                        int done=0,read;
                        while((read=input.Read(buffer,0,buffer.Length))>0){
                            token.ThrowIfCancellationRequested();
                            if(read>file.Size-done)throw new InvalidDataException("Download size exceeded");
                            path.Write(buffer,0,read);
                            done+=read;
                            received(done);
                        }
                    }
                    path.Flush();
                    Verify(file,path);
                    return;
                }
            }
            throw new InvalidDataException("Unresolved download");
        }
        internal static void Download(string cache,CancellationToken token,IProgress<Tuple<int,string>> updates){
            int done=0,index=0;
            foreach(var asset in All){
                token.ThrowIfCancellationRequested();
                string label=asset.Name.EndsWith(".onnx")?"Downloading the Kokoro model":
                    asset.Name.EndsWith(".bin")?"Downloading the voice bank":"Getting the local speech engine";
                int last=-1;
                index++;
                Action<int> report=delegate(int part){
                    int pct=(int)(75L*(done+part)/Total);
                    if(pct==last)return;
                    last=pct;
                    updates.Report(Tuple.Create(pct,label+" ("+index+"/"+All.Length+")"));
                };
                report(0);
                using(var stream=new FileStream(Path.Combine(cache,asset.Name),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                    Fetch(asset,stream,token,report);
                done+=asset.Size;
            }
        }
    }
}
