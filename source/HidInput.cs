// HID report format adapted from OpeniPhone (MIT); see bundled notices.
namespace AirMirror.Control;

interface IHidTransport
{
    bool IsSubscribed(byte id);
    Task SendAsync(byte id, byte[] payload);
}

static class HidReports
{
    public static byte[] Pointer(double x,double y,bool down)
    {
        if(!double.IsFinite(x)||!double.IsFinite(y))throw new ArgumentOutOfRangeException(nameof(x));
        ushort hx=(ushort)Math.Round(Math.Clamp(x,0,1)*32767),hy=(ushort)Math.Round(Math.Clamp(y,0,1)*32767);
        return [(byte)(down?1:0),(byte)hx,(byte)(hx>>8),(byte)hy,(byte)(hy>>8)];
    }
    public static byte[] Mouse(int x,int y,int wheel=0,bool down=false) =>
        [(byte)(down?1:0),unchecked((byte)(sbyte)Math.Clamp(x,-127,127)),unchecked((byte)(sbyte)Math.Clamp(y,-127,127)),unchecked((byte)(sbyte)Math.Clamp(wheel,-127,127))];
    public static byte[] Key(byte key,byte modifiers=0) => [modifiers,0,key,0,0,0,0,0];

    public static (byte Key,byte Modifiers) Translate(char c,bool russian=false)
    {
        if(russian && char.IsLetter(c)) {
            const string ru="йцукенгшщзхъфывапролджэячсмитьбюё", en="qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
            int index=ru.IndexOf(char.ToLowerInvariant(c));
            if(index<0)throw new NotSupportedException("Для этого текста выбери английскую раскладку и на iPhone, и в приложении.");
            var mapped=Translate(en[index]);return(mapped.Key,(byte)(char.IsUpper(c)?2:0));
        }
        if(c is >= 'a' and <= 'z')return((byte)(c-'a'+4),0);
        if(c is >= 'A' and <= 'Z')return((byte)(c-'A'+4),2);
        const string digits="1234567890",shifted="!@#$%^&*()",plain="-=[]\\;'`,./",upper="_+{}|:\"~<>?";
        int i=digits.IndexOf(c);if(i>=0)return((byte)(30+i),0);
        // Punctuation on the Russian hardware layout differs from the US layout.
        if(russian) {
            if(c=='.')return(56,0);if(c==',')return(56,2);
            if(c is '-' or '_')return(45,(byte)(c=='_'?2:0));
            if(c is '=' or '+')return(46,(byte)(c=='+'?2:0));
            const string ruShift="!\"№;%:?*()";
            i=ruShift.IndexOf(c);if(i>=0)return((byte)(30+i),2);
        } else {
            i=shifted.IndexOf(c);if(i>=0)return((byte)(30+i),2);
            byte[] codes=[45,46,47,48,49,51,52,53,54,55,56];
            i=plain.IndexOf(c);if(i>=0)return(codes[i],0);
            i=upper.IndexOf(c);if(i>=0)return(codes[i],2);
        }
        return c switch {' '=>(44,0),'\n'=>(40,0),'\r'=>(0,0),'\t'=>(43,0),_=>throw new NotSupportedException("Символ «"+c+"» не поддерживается в выбранной раскладке. Эмодзи и смешанный текст вводи на iPhone.")};
    }
}

sealed class HidInput(IHidTransport transport)
{
    readonly SemaphoreSlim gate=new(1,1);
    public bool Enabled {get;set;}
    public bool RelativeHeld {get;private set;}
    public async Task Run(Func<Task> action)
    {
        if(!Enabled)throw new InvalidOperationException("Сначала подключи iPhone и включи передачу ввода.");
        await gate.WaitAsync();
        try {if(Enabled)await action();}finally{gate.Release();}
    }
    public Task Tap(double x,double y) => Run(async()=>{
        await transport.SendAsync(3,HidReports.Pointer(x,y,false));
        await Task.Delay(120);
        try {if(Enabled){await transport.SendAsync(3,HidReports.Pointer(x,y,true));await Task.Delay(65);}}
        finally {await Release(3,HidReports.Pointer(x,y,false));}
    });
    public Task Move(int x,int y) => Run(()=>transport.SendAsync(2,HidReports.Mouse(x,y,0,RelativeHeld)));
    public Task Button(bool down) => Run(async()=>{await transport.SendAsync(2,HidReports.Mouse(0,0,0,down));RelativeHeld=down;});
    public Task Wheel(int delta) => Run(()=>transport.SendAsync(2,HidReports.Mouse(0,0,Math.Clamp(delta,-8,8),RelativeHeld)));
    public Task Key(byte key,byte modifiers=0) => Run(async()=>{
        try{await transport.SendAsync(1,HidReports.Key(key,modifiers));await Task.Delay(35);}
        finally{await Release(1,new byte[8]);}
    });
    public Task Home() => Run(async()=>{
        try{await transport.SendAsync(4,[4]);await Task.Delay(60);}finally{await Release(4,[0]);}
    });
    public Task Text(string text,bool russian)
    {
        if(text.Length>1000)throw new ArgumentException("За раз можно передать до 1000 символов.");
        var keys=text.Select(c=>HidReports.Translate(c,russian)).Where(k=>k.Key!=0).ToArray();
        return Run(async()=>{
            try {foreach(var k in keys){if(!Enabled)break;await transport.SendAsync(1,HidReports.Key(k.Key,k.Modifiers));await Task.Delay(25);await transport.SendAsync(1,new byte[8]);await Task.Delay(20);}}
            finally{await Release(1,new byte[8]);}
        });
    }
    async Task Release(byte id,byte[] report)
    {if(transport.IsSubscribed(id))try{await transport.SendAsync(id,report);}catch{/* Continue releasing the other reports on disconnect. */}}
    public async Task Stop()
    {
        Enabled=false;
        await gate.WaitAsync();
        try {await Release(2,new byte[4]);await Release(3,HidReports.Pointer(.5,.5,false));await Release(1,new byte[8]);await Release(4,[0]);RelativeHeld=false;}
        finally{gate.Release();}
    }
}
