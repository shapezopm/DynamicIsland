using DynamicIsland;
internal static partial class HolidayProbe{
static int CheckClockMath(){
static TimeSpan T(double v)=>TimeSpan.FromTicks((long)Math.Round(v*TimeSpan.TicksPerSecond)); double S(double dt,double? prev,double? now)=>FrameLoop.PresentationStep(dt,prev is {} p?T(p):null,now is {} n?T(n):null);
Check(S(.01,null,51)==.01&&S(.01,51,null)==.01,"start / missing presentation clock uses wall time");
Check(S(.01,20,20)==.01&&S(.01,20,19)==.01&&S(.01,20,21)==.01,"duplicate, backward and discontinuous clock safe");
Check(Math.Abs(S(.010,4,4+1/120d)-1/120d)<.0000001,"120Hz presentation delta not scheduling jitter");
Check(Math.Abs(S(.034,3,3+1/30d)-1/30d)<.0000001,"eco accepted samples span four vsync intervals");
Check(Math.Min(.24,S(3,0,3))==.24 && S(.12,500,0)==.12,"paused/rebased and long stalls respect existing elapsed cap");
foreach(int hz in new[]{60,120,144})foreach(bool reverse in new[]{false,true}){
var spring=new Spring(34,300,24){Target=430};var oracle=new Spring(34,300,24){Target=430};double last=0,wall=0,err=0;int end=0,oracleEnd=0;
for(int i=1;i<=280;i++){double now=i/(double)hz,wallNow=now+(i%4-1.5)*.0015;if(reverse&&i==11){spring.Target=oracle.Target=34;}if(reverse&&i==16){spring.Target=oracle.Target=430;}
double expected=(T(now)-T(last)).TotalSeconds;bool s=spring.Advance(S(wallNow-wall,last,now)),o=oracle.Advance(expected);if(!s&&end==0)end=i;if(!o&&oracleEnd==0)oracleEnd=i; err=Math.Max(err,Math.Abs(spring.Value-oracle.Value));last=now;wall=wallNow;}Check(Math.Abs(spring.Value-430)<.001 && err<.00001 && end!=0 && end==oracleEnd,$"spring path & natural settle exactly match content timeline: {hz} Hz, reverse={reverse}, last frame={end}");}
int updates=0;var loop=new FrameLoop(_=>{updates++;return false;},presentationSteps:true);var field=typeof(FrameLoop).GetField("_acceptedRenderTime",Private)!;loop.Start();loop.Stop();field.SetValue(loop,T(9));loop.Start();Check(field.GetValue(loop)==null,"start after pause does not integrate previous presentation");loop.Stop();return 0;
}}
