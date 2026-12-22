using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Windows.Media.Control;

internal partial class MainApp {
    GlobalSystemMediaTransportControlsSessionManager musicManager;
    GlobalSystemMediaTransportControlsSession musicSession;
    bool musicPolling;
    string coverKey;
    readonly DispatcherTimer musicClock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
    static Task<T> MediaResult<T>(Windows.Foundation.IAsyncOperation<T> op){
        var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        op.Completed=(operation,status)=>{try{done.TrySetResult(operation.GetResults());}catch(Exception e){done.TrySetException(e);}};
        return done.Task;
    }
    static void OpenMusicWindow(){
        var folders=new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.LocalApplicationData};
        var browsers=new[]{@"Microsoft\Edge\Application\msedge.exe",@"Google\Chrome\Application\chrome.exe"};
        var browser=browsers.SelectMany(name=>folders.Select(folder=>Path.Combine(Environment.GetFolderPath(folder),name))).FirstOrDefault(File.Exists);
        if(browser==null)throw new InvalidOperationException("Install Edge or Chrome to open the dedicated YouTube Music window.");
        Process.Start(new ProcessStartInfo(browser,"--app=https://music.youtube.com/"){UseShellExecute=false});
    }
    void InitMusic(){
        Button("MusicOpen").Click+=delegate{Navigate("Music","");};
        Button("MusicAccount").Click+=delegate{Try(OpenMusicWindow);};
        Button("MusicSource").Click+=async delegate{await ChooseMusic();};
        Button("MusicToggle").Click+=async delegate{await ControlMusic("toggle");};
        Button("MusicNext").Click+=async delegate{await ControlMusic("next");};
        Button("MusicPrev").Click+=async delegate{await ControlMusic("prev");};
        Button("MusicShuffle").Click+=async delegate{await ControlMusic("shuffle");};
        Button("MusicRepeat").Click+=async delegate{await ControlMusic("repeat");};
        musicClock.Tick+=async delegate{await RefreshMusic();};
        win.Closed+=delegate{musicClock.Stop();musicSession=null;};
    }
    void SetMusicSession(GlobalSystemMediaTransportControlsSession session){
        musicSession=session;Button("MusicSource").Content=session==null?"Connect":"Change source";
        foreach(var n in new[]{"Toggle","Next","Prev","Shuffle","Repeat"})Button("Music"+n).IsEnabled=false;
        coverKey=null;Find<Image>("MusicArt").Source=null;Label("MusicArtist").Text="";Label("MusicTime").Text="";Find<ProgressBar>("MusicProgress").Value=0;
        if(session==null){musicClock.Stop();Label("MusicTrack").Text="Choose Connect to select your music";}
        else musicClock.Start();
    }
    async Task ChooseMusic(){
        var source=Button("MusicSource");source.IsEnabled=false;
        try{
            musicManager=await MediaResult(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var menu=new ContextMenu{PlacementTarget=source,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
            foreach(var session in musicManager.GetSessions()){
                string name=session.SourceAppUserModelId,title="";
                try{var meta=await MediaResult(session.TryGetMediaPropertiesAsync());title=meta.Title;}catch(Exception){}
                var item=new MenuItem{Header=string.IsNullOrWhiteSpace(title)?name:title+"  ·  "+name};
                var chosen=session;item.Click+=async delegate{SetMusicSession(chosen);await RefreshMusic();};menu.Items.Add(item);
            }
            if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header="Start a song in YouTube Music, then reconnect",IsEnabled=false});
            if(musicSession!=null){var off=new MenuItem{Header="Disconnect player"};off.Click+=delegate{SetMusicSession(null);};menu.Items.Add(off);}
            menu.IsOpen=true;
        }catch(Exception){Label("MusicTrack").Text="Windows media sessions are unavailable";}
        finally{source.IsEnabled=true;}
    }
    async Task RefreshMusic(){
        var session=musicSession;if(session==null||musicPolling)return;musicPolling=true;
        try{
            var meta=await MediaResult(session.TryGetMediaPropertiesAsync());if(session!=musicSession)return;
            var info=session.GetPlaybackInfo();
            if(info==null||info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed){SetMusicSession(null);return;}
            bool playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            Button("MusicToggle").Content=playing?"\uE769":"\uE768";
            Button("MusicToggle").ToolTip=playing?"Pause":"Play";
            System.Windows.Automation.AutomationProperties.SetName(Button("MusicToggle"),playing?"Pause":"Play");
            Button("MusicToggle").IsEnabled=playing?info.Controls.IsPauseEnabled:info.Controls.IsPlayEnabled;
            Button("MusicNext").IsEnabled=info.Controls.IsNextEnabled;
            string track=string.IsNullOrWhiteSpace(meta.Title)?"No song information":meta.Title;
            Label("MusicTrack").Text=track;
            Label("MusicArtist").Text=string.Join("  ·  ",new[]{meta.Artist,meta.AlbumTitle}.Where(v=>!string.IsNullOrWhiteSpace(v)));
            Button("MusicPrev").IsEnabled=info.Controls.IsPreviousEnabled;
            Button("MusicShuffle").IsEnabled=info.Controls.IsShuffleEnabled;
            Button("MusicRepeat").IsEnabled=info.Controls.IsRepeatEnabled;
            Button("MusicShuffle").Foreground=Ink(info.IsShuffleActive==true?"#67E8AF":"#E1E9E3");
            var repeat=info.AutoRepeatMode.GetValueOrDefault();
            Button("MusicRepeat").Foreground=Ink((int)repeat!=0?"#67E8AF":"#E1E9E3");
            Button("MusicRepeat").ToolTip="Repeat: "+repeat;
            var timeline=session.GetTimelineProperties();
            var duration=timeline.EndTime-timeline.StartTime;
            double elapsed=(timeline.Position-timeline.StartTime).TotalSeconds;
            if(playing&&timeline.LastUpdatedTime> DateTimeOffset.MinValue)
                elapsed+=Math.Max(0,(DateTimeOffset.UtcNow-timeline.LastUpdatedTime).TotalSeconds)*(info.PlaybackRate??1);
            elapsed=Math.Max(0,Math.Min(elapsed,duration.TotalSeconds));
            Label("MusicTime").Text=duration.TotalSeconds>0?ClockText(elapsed)+" / "+ClockText(duration.TotalSeconds):"";
            Find<ProgressBar>("MusicProgress").Value=duration.TotalSeconds>0?elapsed/duration.TotalSeconds:0;
            var key=track+"\n"+Label("MusicArtist").Text;
            if(coverKey!=key){
                coverKey=key;Find<Image>("MusicArt").Source=null;
                if(meta.Thumbnail!=null)try{
                    using(var stream=await MediaResult(meta.Thumbnail.OpenReadAsync()))
                    using(var reader=new Windows.Storage.Streams.DataReader(stream)){
                        if(stream.Size>0&&stream.Size<=4194304){
                            uint size=await MediaResult<uint>(reader.LoadAsync((uint)stream.Size));var bytes=new byte[size];reader.ReadBytes(bytes);
                            if(session==musicSession&&coverKey==key)Find<Image>("MusicArt").Source=DecodeFace(bytes);
                        }
                    }
                }catch(Exception){}
            }
        }catch(Exception){if(session==musicSession)SetMusicSession(null);}
        finally{musicPolling=false;}
    }
    static string ClockText(double seconds){return ((int)seconds/60)+":"+((int)seconds%60).ToString("D2");}
    async Task ControlMusic(string action){
        var session=musicSession;if(session==null)return;
        try{
            bool ok;
            var info=session.GetPlaybackInfo();
            if(action=="shuffle")ok=await MediaResult(session.TryChangeShuffleActiveAsync(info.IsShuffleActive!=true));
            else if(action=="repeat")ok=await MediaResult(session.TryChangeAutoRepeatModeAsync((Windows.Media.MediaPlaybackAutoRepeatMode)(((int)info.AutoRepeatMode.GetValueOrDefault()+1)%3)));
            else if(action=="prev")ok=await MediaResult(session.TrySkipPreviousAsync());
            else if(action=="next")ok=await MediaResult(session.TrySkipNextAsync());
            else if(session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                ok=await MediaResult(session.TryPauseAsync());
            else ok=await MediaResult(session.TryPlayAsync());
            await RefreshMusic();if(!ok)Label("MusicTrack").Text="The music source declined that control";
        }catch(Exception){if(session==musicSession)SetMusicSession(null);}
    }
}
