using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.Foundation;
using Point=System.Windows.Point;

internal partial class MainApp {
    static async Task CameraReady(IAsyncInfo op){
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while(op.Status==AsyncStatus.Started){
            if(elapsed.Elapsed.TotalSeconds>15){op.Cancel();throw new TimeoutException("Camera timed out.");}
            await Task.Delay(25);
        }
        if(op.Status==AsyncStatus.Error)throw op.ErrorCode;
        if(op.Status==AsyncStatus.Canceled)throw new OperationCanceledException();
    }
    static async Task<T> CameraResult<T>(IAsyncOperation<T> op){await CameraReady(op);return op.GetResults();}
    void WebcamBatch(Tuple<string,string,string,int,string,string> choice){
        var dialog=Popup("Webcam scan",900,720);
        var layout=new DockPanel{Margin=new Thickness(14)};dialog.Content=layout;
        var row=new WrapPanel();Dock(layout,row,System.Windows.Controls.Dock.Top);
        var devices=new ComboBox{DisplayMemberPath="Name",MinWidth=160};
        var start=new Button{Content="Start camera",IsEnabled=false};
        var zoom=new Slider{Minimum=1,Maximum=3,Value=1,Width=110,VerticalAlignment=VerticalAlignment.Center};
        var focus=new Button{Content="Focus",IsEnabled=false};
        var rotate=new Button{Content="Rotate 90�"};
        foreach(var item in new UIElement[]{devices,start,focus,rotate,Txt("Zoom",14),zoom})row.Children.Add(item);
        var status=Txt("Finding cameras�",14);status.TextWrapping=TextWrapping.Wrap;Dock(layout,status,System.Windows.Controls.Dock.Bottom);
        var save=new Button{Content="Capture and review",IsEnabled=false};Dock(layout,save,System.Windows.Controls.Dock.Bottom);
        var panel=new StackPanel{Width=190,Margin=new Thickness(12,0,0,0)};
        Dock(layout,panel,System.Windows.Controls.Dock.Right);
        panel.Children.Add(Txt("Latest capture",16));
        var thumbnail=new System.Windows.Controls.Image{MaxHeight=235};panel.Children.Add(thumbnail);
        var match=Txt("Click a card to select it, then press Capture and review.",14);match.TextWrapping=TextWrapping.Wrap;panel.Children.Add(match);
        var surface=new Canvas();var image=new System.Windows.Controls.Image();surface.Children.Add(image);
        layout.Children.Add(new Viewbox{Child=surface});
        MediaCapture camera=null;MediaFrameReader reader=null;bool closed=false;int queued=0,turns=0,page=0;
        string location=choice.Item3,batch=null;WebcamSample current=null;
        Point? target=null;Int32Rect viewport=Int32Rect.Empty;
        int selection=0;bool sampling=false;
        var samples=new System.Collections.Generic.List<WebcamSample>();
        rotate.Click+=delegate{turns=(turns+1)%4;selection++;};
        var heartbeat=System.Diagnostics.Stopwatch.StartNew();
        var watchdog=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        watchdog.Tick+=delegate{
            if(heartbeat.Elapsed.TotalSeconds>5){current=null;save.IsEnabled=false;image.Source=null;status.Text="No video frames. Close other camera previews and restart the camera.";}}; 
        Action release=delegate{selection++;target=null;viewport=Int32Rect.Empty;watchdog.Stop();if(reader!=null){reader.Dispose();reader=null;}if(camera!=null){camera.Dispose();camera=null;}current=null;save.IsEnabled=focus.IsEnabled=false;image.Source=null;};
        dialog.Closed+=delegate{closed=true;release();};
        focus.Click+=async delegate{try{var op=camera.VideoDeviceController.FocusControl.FocusAsync();await CameraReady(op);op.GetResults();}catch(Exception e){status.Text=e.Message;}};
        start.Click+=async delegate{
            release();start.IsEnabled=devices.IsEnabled=false;
            var opening=new MediaCapture();MediaFrameReader pending=null;
            try{
                var device=(DeviceInformation)devices.SelectedItem;
                var init=opening.InitializeAsync(new MediaCaptureInitializationSettings{VideoDeviceId=device.Id,StreamingCaptureMode=StreamingCaptureMode.Video,MemoryPreference=MediaCaptureMemoryPreference.Cpu});
                await CameraReady(init);init.GetResults();if(closed)return;
                var source=opening.FrameSources.Values.Where(s=>s.Info.SourceKind==MediaFrameSourceKind.Color).OrderByDescending(s=>s.Info.MediaStreamType==MediaStreamType.VideoPreview).FirstOrDefault();
                if(source==null)throw new IOException("No color stream available.");
                pending=await CameraResult(opening.CreateFrameReaderAsync(source,MediaEncodingSubtypes.Bgra8));
                pending.FrameArrived+=(sender,args)=>{
                    if(Interlocked.CompareExchange(ref queued,1,0)!=0)return;
                    bool posted=false;
                    try{
                        using(var frame=sender.TryAcquireLatestFrame()){
                            if(frame==null||frame.VideoMediaFrame==null)return;
                            using(var bmp=frame.VideoMediaFrame.SoftwareBitmap){
                                if(bmp==null)return;
                                int w=bmp.PixelWidth,h=bmp.PixelHeight;var bytes=new byte[checked(w*h*4)];
                                var buffer=new Windows.Storage.Streams.Buffer((uint)bytes.Length);bmp.CopyToBuffer(buffer);
                                using(var data=DataReader.FromBuffer(buffer))data.ReadBytes(bytes);
                                var candidates=CardOutline.Candidates(bytes,w,h);
                                var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,bytes,w*4);bitmap.Freeze();
                                dialog.Dispatcher.BeginInvoke(new Action(delegate{
                                    try{
                                        if(closed||reader!=sender)return;
                                        heartbeat.Restart();
                                        int vw=Math.Max(1,(int)(w/zoom.Value)),vh=Math.Max(1,(int)(h/zoom.Value));
                                        var view=new Int32Rect((w-vw)/2,(h-vh)/2,vw,vh);
                                        surface.Width=image.Width=vw;surface.Height=image.Height=vh;
                                        surface.LayoutTransform=new RotateTransform(turns*90);
                                        image.Source=new CroppedBitmap(bitmap,view);current=null;
                                        viewport=view;
                                        var visible=candidates.Where(q=>q.All(p=>p.X>=view.X&&p.X<view.X+vw&&p.Y>=view.Y&&p.Y<view.Y+vh));
                                        Point[] corners=target.HasValue?visible.Where(q=>WebcamSample.Contains(q,target.Value)).OrderByDescending(WebcamSample.Area).FirstOrDefault():visible.OrderByDescending(WebcamSample.Area).FirstOrDefault();
                                        bool detected=corners!=null;
                                        if(!detected&&target.HasValue){
                                            int fh=Math.Max(2,(int)(vh*.72)),fw=Math.Min(vw,(int)(fh*.716));
                                            double x=Math.Max(view.X,Math.Min(view.X+vw-fw,target.Value.X-fw*.5));
                                            double y=Math.Max(view.Y,Math.Min(view.Y+vh-fh,target.Value.Y-fh*.5));
                                            corners=new[]{new Point(x,y),new Point(x+fw-1,y),new Point(x+fw-1,y+fh-1),new Point(x,y+fh-1)};
                                        }
                                        if(corners!=null){
                                            current=new WebcamSample{Pixels=bytes,Width=w,Height=h,Corners=corners,Turns=turns,Detected=detected};
                                            if(sampling&&samples.Count<6)samples.Add(current);
                                        }
                                        save.IsEnabled=!sampling&&current!=null;
                                        status.Text=(sampling?"Choosing a sharp frame�":detected?"Card ready for capture.":target.HasValue?"Selected area ready for capture.":"Click a card to select it.")+"   Captured: "+page;
                                    }finally{Interlocked.Exchange(ref queued,0);}
                                }));posted=true;
                            }
                        }
                    }catch(Exception ex){System.Diagnostics.Trace.WriteLine(ex.Message);}
                    finally{if(!posted)Interlocked.Exchange(ref queued,0);}
                };
                if(await CameraResult(pending.StartAsync())!=MediaFrameReaderStartStatus.Success)throw new IOException("Could not start the video stream.");
                if(closed)return;
                camera=opening;opening=null;reader=pending;pending=null;
                focus.IsEnabled=camera.VideoDeviceController.FocusControl.Supported;
                status.Text="Waiting for video�";heartbeat.Restart();watchdog.Start();
            }catch(Exception ex){status.Text=ex.Message;}
            finally{if(pending!=null)pending.Dispose();if(opening!=null)opening.Dispose();devices.IsEnabled=start.IsEnabled=!closed;}
        };
        dialog.Loaded+=async delegate{try{
            var list=await CameraResult(DeviceInformation.FindAllAsync(DeviceClass.VideoCapture));
            if(closed)return;devices.ItemsSource=list;devices.SelectedIndex=list.Count>0?0:-1;
            status.Text=list.Count>0?"Select a camera and click Start camera.":"No camera found.";start.IsEnabled=list.Count>0;
        }catch(Exception ex){status.Text=ex.Message;}};
        Func<Task> capture=async delegate{
            if(sampling||closed||reader==null)return;
            sampling=true;samples.Clear();int version=selection;
            if(current!=null)samples.Add(current);save.IsEnabled=false;
            try{
                for(int i=0;i<15&&samples.Count<6&&version==selection&&!closed;i++)await Task.Delay(55);
                if(version!=selection||closed||samples.Count==0)return;
                var frames=samples.ToArray();
                var picture=await Task.Run(()=>frames.OrderByDescending(f=>f.Detected).ThenByDescending(f=>f.Quality()).First().Render());
                if(closed||version!=selection)return;
                bool sectioned=Storage.IsDrawerBox(location)||(Storage.IsSlot(location)&&location.Contains("("));
                if(sectioned&&(StoredAt(location)>=150||BoxSpace(Storage.BoxOf(location))<=0)){MessageBox.Show(dialog,"Location is full.");return;}
                if(batch==null)batch=cat.StartBatch(choice.Item1,choice.Item2,location,choice.Item5,choice.Item6,true);
                string path=Path.Combine(cat.Inbox,ScanBatch.FileName(batch,page+1));
                var png=new PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
                using(var output=File.Create(path+".new"))png.Save(output);File.Move(path+".new",path);
                thumbnail.Source=picture;match.Text="Recognizing capture...";page++;capturedLocations[path]=location;
                var review=PrintingWindow(dialog);
                review.Content=Txt("Recognizing your capture...",22);
                review.Loaded+=async delegate{
                    try{
                        await ImportQueued(new[]{path},true);
                        while(review.IsVisible&&(activeImport==path||jobs.Contains(path)))await Task.Delay(100);
                        if(!review.IsVisible)return;
                        var card=cat.Live.FirstOrDefault(c=>c.Source==Path.GetFileName(path));
                        if(card==null){match.Text="No new capture imported. Check import status.";review.Close();return;}
                        match.Text=card.Display+"  "+card.Set+" #"+card.Number+"  (needs review)";
                        ShowPrinting(review,card,0,chosen=>{
                            var live=cat.Live.FirstOrDefault(c=>c.Id==card.Id);
                            if(live!=null){
                                byte[] example=null;
                                if(LocalRecognition.Ready)try{example=File.ReadAllBytes(cat.ImageOf(live));}catch(IOException){}
                                cat.Replace(live,chosen.Approve(live));
                                if(example!=null)Task.Run(()=>LocalRecognition.Run(cat.ScryfallFolder,example,live.Rotation,chosen,new ScryfallCard[0]));
                                match.Text=chosen.name+"  "+chosen.set+" #"+chosen.collector_number+"  (approved)";
                                RecordPrices();Refresh();
                            }
                            review.DialogResult=true;
                        });
                    }catch(Exception ex){if(review.IsVisible)review.Content=Txt(ex.Message,16);}
                };
                review.ShowDialog();
                if(sectioned&&(StoredAt(location)>=150||BoxSpace(Storage.BoxOf(location))<=0)){
                    var next=NextSection(location);if(!Divider(location,StoredAt(location),next,picture,path)){dialog.Close();return;}
                    location=next;batch=null;
                }
            }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Capture failed");}
            finally{sampling=false;samples.Clear();save.IsEnabled=current!=null;}
        };
        save.Click+=async delegate{await capture();};
        surface.MouseLeftButtonDown+= (sender,args)=>{
            if(sampling||viewport.IsEmpty||image.Source==null)return;
            var p=args.GetPosition(surface);target=new Point(viewport.X+p.X,viewport.Y+p.Y);
            current=null;save.IsEnabled=false;selection++;
        };
        zoom.ValueChanged+=delegate{target=null;current=null;selection++;};
        dialog.ShowDialog();
    }
}
