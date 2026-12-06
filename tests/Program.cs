using AirMirror.Control;
int passed=0;
void Check(bool condition,string name){if(!condition)throw new Exception(name);Console.WriteLine("PASS "+name);passed++;}
Check(HidReports.Pointer(-1,2,true).SequenceEqual(new byte[]{1,0,0,255,127}),"HID pointer clamps and uses little endian");
Check(HidReports.Mouse(-200,200,-200,true).SequenceEqual(new byte[]{1,129,127,129}),"relative movement clamps signed HID bytes");
Check(HidReports.Translate('Я',true)==(29,2),"Russian uppercase uses physical US-Z with Shift");
Check(HidReports.Translate('ё',true)==(53,0),"Russian yo key");
bool wrongLayoutRejected=false;try{HidReports.Translate('ё',false);}catch(NotSupportedException){wrongLayoutRejected=true;}
Check(wrongLayoutRejected,"Russian text is rejected in the US layout before sending");
Check(HidReports.Translate('?',true)==(36,2),"Russian punctuation uses Shift+7");
var center=VideoCoordinates.Map(1000,500,9.0/19.5,500,250);
Check(center!=null&&Math.Abs(center.Value.X-.5)<1e-9&&Math.Abs(center.Value.Y-.5)<1e-9,"letterboxed portrait center maps to phone center");
Check(VideoCoordinates.Map(1000,500,9.0/19.5,5,250)==null,"clicks in black margins are rejected");
Check(VideoCoordinates.Map(0,500,1,0,0)==null,"empty video cannot map input");
var transport=new FakeTransport();var input=new HidInput(transport){Enabled=true};
await input.Tap(.25,.75);
Check(transport.Reports.Select(x=>x.Id).SequenceEqual(new byte[]{3,3,3})&&transport.Reports[^1].Payload[0]==0,"tap positions, presses and releases");
transport.Reports.Clear();transport.FailOnPressedKey=true;
try{await input.Key(4);}catch(IOException){}
Check(transport.Reports[^1].Id==1&&transport.Reports[^1].Payload.All(x=>x==0),"key release is attempted after a send failure");
transport.FailOnPressedKey=false;transport.Reports.Clear();
try{await input.Text("hello🙂",false);}catch(NotSupportedException){}
Check(transport.Reports.Count==0,"unsupported text is validated before any character is sent");
await input.Button(true);await input.Stop();
var releases=transport.Reports.TakeLast(4).ToArray();
Check(!input.Enabled&&!input.RelativeHeld&&releases.Select(x=>x.Id).SequenceEqual(new byte[]{2,3,1,4})&&releases.All(x=>x.Payload[0]==0),"stopping clears held input and releases every report");
int count=transport.Reports.Count;
try{await input.Key(4);}catch(InvalidOperationException){}
Check(transport.Reports.Count==count,"disabled input sends nothing");
var slow=new FakeTransport{DelayMs=12};var queued=new HidInput(slow){Enabled=true};
var typing=queued.Text(new string('a',50),false);await Task.Delay(25);await queued.Stop();await typing;
Check(slow.Reports.Count(x=>x.Id==1&&x.Payload[2]==4)<50&&slow.Reports[^2].Payload.All(x=>x==0),"stop interrupts queued typing and releases keys");
Console.WriteLine($"{passed} input checks passed. These checks use a fake transport, not an iPhone.");
sealed class FakeTransport:IHidTransport
{
    public readonly List<(byte Id,byte[] Payload)> Reports=[];
    public bool FailOnPressedKey;
    public int DelayMs;
    public bool IsSubscribed(byte id)=>true;
    public async Task SendAsync(byte id,byte[] payload){Reports.Add((id,payload));if(DelayMs>0)await Task.Delay(DelayMs);if(FailOnPressedKey&&id==1&&payload[2]!=0)throw new IOException("simulated disconnect");}
}
