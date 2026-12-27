using System.Runtime.InteropServices;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

sealed class PluginStub : IDalamudPluginInterface { public void Create<T>() {} }
sealed class PeScanner : ISigScanner, IDisposable
{
    private readonly byte[] file;
    private readonly int textRaw;
    private readonly int textRawSize;
    public bool WrongSingleton;
    public ModuleStub Module { get; } = new();
    public int TextSectionOffset { get; private set; }
    public int DataSectionOffset { get; private set; }
    public int RDataSectionOffset { get; private set; }
    public int TextSectionSize { get; private set; }
    public int DataSectionSize { get; private set; }
    public int RDataSectionSize { get; private set; }
    public PeScanner(string path)
    {
        file = File.ReadAllBytes(path);
        // The test maps the known image into a private buffer. Reject other builds before reading section offsets.
        if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file)) !=
            "15a24e8e26491b0cd0cb210897b8cc3540b786cf9d982e4102f6681fefdb3fb4")
            throw new InvalidDataException("Expected the CN 2026.11.25.0000.0000 client");
        var pe=BitConverter.ToInt32(file,0x3c);
        var imageSize=BitConverter.ToInt32(file,pe+24+56);Module.BaseAddress=Marshal.AllocHGlobal(imageSize);
        Marshal.Copy(new byte[imageSize],0,Module.BaseAddress,imageSize);
        var optionalSize=BitConverter.ToUInt16(file,pe+20);var count=BitConverter.ToUInt16(file,pe+6);
        for(var i=0;i<count;i++)
        {
            var at=pe+24+optionalSize+40*i;
            var name=System.Text.Encoding.ASCII.GetString(file,at,8).TrimEnd('\0');
            var size=BitConverter.ToInt32(file,at+8);var rva=BitConverter.ToInt32(file,at+12);
            var rawSize=BitConverter.ToInt32(file,at+16);var raw=BitConverter.ToInt32(file,at+20);
            if(rawSize>0)Marshal.Copy(file,raw,Module.BaseAddress+rva,rawSize);
            if(name==".text"){TextSectionOffset=rva;TextSectionSize=size;textRaw=raw;textRawSize=rawSize;}
            if(name==".rdata"){RDataSectionOffset=rva;RDataSectionSize=size;}
            if(name==".data"){DataSectionOffset=rva;DataSectionSize=size;}
        }
    }
    public nint ScanText(string signature)
    {
        var pattern=signature.Split(' ').Select(x=>x=="??"?(byte?)null:Convert.ToByte(x,16)).ToArray();
        var found=-1;
        for(var i=0;i<=textRawSize-pattern.Length;i++)
        {
            var matches=true;
            for(var j=0;j<pattern.Length;j++)if(pattern[j] is byte v && file[textRaw+i+j]!=v){matches=false;break;}
            if(!matches)continue;
            if(found>=0)throw new InvalidOperationException("Signature is not unique");found=i;
        }
        if(found<0)throw new InvalidOperationException("Signature not found");
        return Module.BaseAddress+TextSectionOffset+found;
    }
    public nint GetStaticAddressFromSig(string signature)
    {
        if(WrongSingleton)return Module.BaseAddress+0x2A99758;
        var instruction=ScanText(signature);return instruction+7+Marshal.ReadInt32(instruction,3);
    }
    public void Dispose(){Marshal.FreeHGlobal(Module.BaseAddress);}
}
