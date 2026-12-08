using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MoldCore.BodyText;

namespace MoldCoreV2_vst_OnPremise2025_00000143_A_1 {
 public sealed partial class ThisApplication {
  private static BodyTextForm _bodyTextForm;
  internal static void OpenBodyText() {
   if(_bodyTextForm==null||_bodyTextForm.IsDisposed)_bodyTextForm=new BodyTextForm();
   _bodyTextForm.Show();_bodyTextForm.BringToFront();
  }
  internal sealed class BodyTextForm:Form {
   readonly Color Bg=Color.FromArgb(18,20,25),Surface=Color.FromArgb(29,34,42),Fg=Color.FromArgb(231,237,245);
   TextBox _text;ComboBox _font,_kind,_anchor;CheckBox _mirror,_reverse;
   NumericUpDown _height,_width,_depth,_spacing,_linegap,_angle,_x,_y,_fontSize;
   Label _targetLabel,_planeLabel,_status;RichTextBox _log;TextPreview _preview;Label _sizeInfo;
   TableLayoutPanel _settings;FlowLayoutPanel _actions;System.Windows.Forms.Timer _previewTimer;
   object _app,_part,_editor,_body,_plane;
   TextBinding _binding;TextResult _last,_ghost;TextBinding _ghostBinding;
   bool _busy,_syncSize;
   internal BodyTextForm() {
    Text="模芯工坊 · 平面刻字";ClientSize=new Size(1060,760);MinimumSize=new Size(960,740);
    StartPosition=FormStartPosition.CenterScreen;Font=new Font("Microsoft YaHei UI",9F);BackColor=Bg;ForeColor=Fg;
    try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
    var main=Grid(1);main.Padding=new Padding(20);main.RowCount=4;
    main.RowStyles.Add(new RowStyle(SizeType.Absolute,58));main.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    main.RowStyles.Add(new RowStyle(SizeType.Absolute,44));main.RowStyles.Add(new RowStyle(SizeType.Absolute,28));Controls.Add(main);
    var title=Label("平面刻字",16,true);main.Controls.Add(title,0,0);
    var content=Grid(2);content.ColumnStyles.Clear();content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,370));content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));main.Controls.Add(content,0,1);
    _settings=Grid(2);_settings.BackColor=Surface;_settings.Padding=new Padding(12);_settings.Margin=new Padding(0,0,14,8);
    _settings.ColumnStyles.Clear();_settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));_settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));content.Controls.Add(_settings,0,0);
    int row=0;
    var selectBody=Button("选择目标实体 Body",PickBody);_targetLabel=Label("未选择目标实体",9,false);
    Row(ref row,"目标实体",selectBody,36);Span(ref row,_targetLabel,26);
    var selectPlane=Button("选择刻字平面",PickPlane);_planeLabel=Label("未选择平面",9,false);
    Row(ref row,"支撑平面",selectPlane,36);Span(ref row,_planeLabel,26);
    var positioning=Grid(2);
    positioning.Controls.Add(Button("选择已有点",PickPoint),0,0);
    positioning.Controls.Add(Button("原生Point建点…",NewPointDialog),1,0);
    foreach(Control c in positioning.Controls)c.Dock=DockStyle.Fill;
    Row(ref row,"定位点",positioning,34);
    _anchor=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};_anchor.Items.AddRange(new object[]{"左下角","下方居中","右下角","左侧居中","文字中心（推荐）","右侧居中","左上角","上方居中","右上角"});_anchor.SelectedIndex=4;Dark(_anchor);Row(ref row,"点对齐文字",_anchor,32);
    _text=new TextBox{Multiline=true,Text="模芯123",AcceptsReturn=true,ScrollBars=ScrollBars.Vertical};Dark(_text);Row(ref row,"刻字内容",_text,64);
    _font=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};Dark(_font);
    foreach(var family in FontFamily.Families){if(family.IsStyleAvailable(FontStyle.Regular))_font.Items.Add(family.Name);family.Dispose();}
    using(var preferred=new FontFamily("Microsoft YaHei"))_font.SelectedItem=preferred.Name;
    if(_font.SelectedIndex<0)throw new Exception("未能加载默认中文字体");Row(ref row,"字体",_font,32);
    _fontSize=Number(5,0.5m,100,2);_fontSize.ValueChanged+=delegate{SyncFontSize(false);};Row(ref row,"字体大小 mm",_fontSize,32);
    _sizeInfo=Label("字体大小 5.00 mm ｜ 实际尺寸 —",9,false);Span(ref row,_sizeInfo,22);
    _kind=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};_kind.Items.AddRange(new object[]{"凹刻（去除材料）","凸字（增加材料）"});_kind.SelectedIndex=0;Dark(_kind);Row(ref row,"加工方式",_kind,32);
    _height=Number(5,0.5m,100,2);_height.ValueChanged+=delegate{SyncFontSize(true);};_depth=Number(0.5m,0.01m,50,2);_width=Number(1,0.1m,10,2);
    _spacing=Number(0,0,100,2);_linegap=Number(2,0,100,2);_angle=Number(0,-360,360,1);
    _x=Number(0,-100000,100000,2);_y=Number(0,-100000,100000,2);
    ParameterPair(ref row,"字高 mm",_height,"字深 mm",_depth);
    ParameterPair(ref row,"字宽比",_width,"字距 mm",_spacing);
    ParameterPair(ref row,"行距 mm",_linegap,"旋转 °",_angle);
    ParameterPair(ref row,"偏移 X",_x,"偏移 Y",_y);
    var switches=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0)};
    _mirror=new CheckBox{Text="镜像文字",AutoSize=true,ForeColor=Fg};_reverse=new CheckBox{Text="反转加工方向",AutoSize=true,ForeColor=Fg};switches.Controls.Add(_mirror);switches.Controls.Add(_reverse);Span(ref row,switches,30);
    _settings.AutoScroll=true;
    var right=Grid(1);right.RowCount=3;right.RowStyles.Add(new RowStyle(SizeType.Absolute,30));right.RowStyles.Add(new RowStyle(SizeType.Percent,65));right.RowStyles.Add(new RowStyle(SizeType.Percent,35));content.Controls.Add(right,1,0);
    right.Controls.Add(Label("按选面时视图定方向 · 正视刻字面时与此排版一致",9,false),0,0);
    _preview=new TextPreview{Dock=DockStyle.Fill,BackColor=Bg,ForeColor=Fg,Margin=new Padding(0,0,0,12)};right.Controls.Add(_preview,0,1);
    _log=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,BorderStyle=BorderStyle.None};Dark(_log);right.Controls.Add(_log,0,2);
    _actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};main.Controls.Add(_actions,0,2);
    _actions.Controls.Add(Button("关闭",delegate{if(!_busy)Close();}));
    var generate=Button("生成刻字",delegate{Generate(false);});generate.BackColor=Color.FromArgb(36,126,237);generate.Width=156;generate.Font=new Font(Font,FontStyle.Bold);_actions.Controls.Add(generate);
    _actions.Controls.Add(Button("3D 预览位置",delegate{Generate(true);}));
    var more=Button("更多操作 ▾",delegate{});var menu=new ContextMenuStrip();
    menu.Items.Add("新刻字（保留已有结果）",null,delegate{_last=null;_status.Text="已开始新刻字，已有结果保留";Log("下一次生成不替换之前结果");});
    menu.Items.Add("读取本次 CATIA 参数",null,delegate{ReadParameters();});
    menu.Items.Add("清除3D预览",null,delegate{ClearGhost();});
    menu.Items.Add("显示本次结果",null,delegate{ViewResult();});
    menu.Items.Add("正视刻字面（方向对照）",null,delegate{try{if(_binding!=null)_binding.FaceView();}catch(Exception e){Log(e.Message);}});
    menu.Items.Add("定位到面中心",null,delegate{CenterPosition();});
    more.ContextMenuStrip=menu;more.Click+=delegate{if(!_busy)menu.Show(more,new Point(0,-menu.PreferredSize.Height));};more.Disposed+=delegate{menu.Dispose();};_actions.Controls.Add(more);
    _status=Label("直接在所选Body内刻字；修改文字或尺寸后，再点生成刻字即可重建。",9,false);main.Controls.Add(_status,0,3);
    _previewTimer=new System.Windows.Forms.Timer{Interval=250};_previewTimer.Tick+=delegate{_previewTimer.Stop();RefreshPreview();};
    WireChanges(_settings);RefreshPreview();
    FormClosing+=delegate(object sender,FormClosingEventArgs e){if(_busy)e.Cancel=true;};
   }
   protected override void Dispose(bool disposing){if(disposing&&_previewTimer!=null){_previewTimer.Dispose();_previewTimer=null;}base.Dispose(disposing);}
   TableLayoutPanel Grid(int n){var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=n,Margin=new Padding(0)};for(int i=0;i<n;i++)p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/n));return p;}
   Label Label(string s,float size,bool bold){return new Label{Text=s,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=Fg,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),Margin=new Padding(0,0,4,0)};}
   void Dark(Control c){c.BackColor=Color.FromArgb(15,19,25);c.ForeColor=Fg;c.Dock=DockStyle.Fill;c.Margin=new Padding(0,2,0,2);}
   Button Button(string s,Action action){return Button(s,action,true);}
   Button Button(string s,Action action,bool guard){var b=new Button{Text=s,Width=118,Height=32,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(41,53,69),ForeColor=Fg,Margin=new Padding(6,4,0,4)};b.FlatAppearance.BorderColor=Color.FromArgb(67,85,106);b.Click+=delegate{if(!guard||!_busy)action();};return b;}
   NumericUpDown Number(decimal value,decimal min,decimal max,int decimals){var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,DecimalPlaces=decimals,Increment=decimals==1?1:0.1m};Dark(n);return n;}
   void Row(ref int row,string name,Control c,int height){_settings.RowStyles.Add(new RowStyle(SizeType.Absolute,height));_settings.Controls.Add(Label(name,9,false),0,row);c.Dock=DockStyle.Fill;_settings.Controls.Add(c,1,row++);}
   void Span(ref int row,Control c,int height){_settings.RowStyles.Add(new RowStyle(SizeType.Absolute,height));_settings.Controls.Add(c,0,row);_settings.SetColumnSpan(c,2);row++;}
   void ParameterPair(ref int row,string left,Control first,string right,Control second){var pair=Grid(4);pair.ColumnStyles.Clear();pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,64));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,64));pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));pair.Controls.Add(Label(left,9,false),0,0);pair.Controls.Add(first,1,0);pair.Controls.Add(Label(right,9,false),2,0);pair.Controls.Add(second,3,0);first.Margin=new Padding(0,2,8,2);Span(ref row,pair,34);}
   void WireChanges(Control root){foreach(Control c in root.Controls){if(c is TextBox)c.TextChanged+=Changed;if(c is ComboBox)((ComboBox)c).SelectedIndexChanged+=Changed;if(c is NumericUpDown)((NumericUpDown)c).ValueChanged+=Changed;if(c is CheckBox)((CheckBox)c).CheckedChanged+=Changed;WireChanges(c);}}
   void Changed(object sender,EventArgs e){if(_previewTimer!=null){_previewTimer.Stop();_previewTimer.Start();}}
   TextOptions Options(){return new TextOptions{Text=_text.Text,Font=Convert.ToString(_font.SelectedItem),Height=(double)_height.Value,Depth=(double)_depth.Value,WidthRatio=(double)_width.Value,Spacing=(double)_spacing.Value,LineGap=(double)_linegap.Value,Angle=(double)_angle.Value,X=(double)_x.Value,Y=(double)_y.Value,Raised=_kind.SelectedIndex==1,Mirror=_mirror.Checked,Reverse=_reverse.Checked,Anchor=_anchor.SelectedIndex};}
void RefreshPreview(){ContourData cd=null;try{cd=TextContours.Build(Options());_preview.Data=cd;_preview.Error=null;}catch(Exception e){_preview.Data=null;_preview.Error=e.Message;}_preview.Invalidate();if(_sizeInfo!=null&&cd!=null)_sizeInfo.Text="字体大小 "+_fontSize.Value.ToString("F2")+" mm ｜ 实际尺寸 "+cd.Bounds.Width.ToString("F2")+" × "+cd.Bounds.Height.ToString("F2")+" mm";}
void SyncFontSize(bool fromHeight){if(_syncSize||_fontSize==null)return;_syncSize=true;try{if(fromHeight)_fontSize.Value=_height.Value;else _height.Value=_fontSize.Value;}finally{_syncSize=false;}}
   void Log(string s){_log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+s+Environment.NewLine);_log.ScrollToCaret();}
   void ReportFailure(string operation,Exception error){
    Exception cause=error.GetBaseException();string code="0x"+cause.HResult.ToString("X8");
    Log("[FAIL] "+operation+"："+error.Message+"（"+code+"）");
    try{
     string folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"模芯工坊","Logs");System.IO.Directory.CreateDirectory(folder);
     string path=System.IO.Path.Combine(folder,"engraving-"+DateTime.Now.ToString("yyyyMMdd")+".log");
     string exe=Application.ExecutablePath,hash;
     using(var sha=System.Security.Cryptography.SHA256.Create())using(var stream=System.IO.File.OpenRead(exe))hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
     string details=Environment.NewLine+"=== "+DateTime.Now.ToString("s")+" R95 / "+operation+" ==="+Environment.NewLine
      +"EXE="+exe+Environment.NewLine+"SHA256="+hash+Environment.NewLine
      +"ProcessBits="+(IntPtr.Size*8)+" CLR="+Environment.Version+" OS="+Environment.OSVersion+Environment.NewLine
      +"Font="+Convert.ToString(_font.SelectedItem)+" Characters="+_text.TextLength+" Height="+_height.Value+" Depth="+_depth.Value+" Angle="+_angle.Value+" Anchor="+_anchor.SelectedIndex+Environment.NewLine
      +"HRESULT="+code+Environment.NewLine+error.ToString()+Environment.NewLine;
     System.IO.File.AppendAllText(path,details,System.Text.Encoding.UTF8);Log("诊断日志："+path);
    }catch(Exception logError){Log("[WARN] 诊断日志未能保存："+logError.Message);Log(error.ToString());}
   }
   void RunSelection(Action action){if(_busy)return;_busy=true;try{Hide();ThisApplication.R11BringCatiaFront();action();}catch(OperationCanceledException e){Log(e.Message);}catch(Exception e){ReportFailure("选择目标或定位",e);}finally{Show();Activate();_busy=false;}}
   object Select(object app,object[] filters,string prompt,bool reference){dynamic a=app,sel=a.ActiveEditor.Selection;string msg=prompt;string status=sel.SelectElement2(filters,ref msg,ThisApplication.R11SelCount(sel)==1);if(status!="Normal")throw new OperationCanceledException("选择已取消，保留上次输入");dynamic item=ThisApplication.R11SelItem(sel,1);return reference?(object)item.Reference:(object)item.Value;}
   void PickBody(){RunSelection(delegate {
    object app=ThisApplication.R11App();dynamic part=ThisApplication.R11GetPart(app);dynamic editor=((dynamic)app).ActiveEditor;
    object body=Select(app,new object[]{"Body"},"请选择目标实体 Body（可在树中选择）",false);bool owned=false;
    for(int i=1;i<=part.Bodies.Count;i++)if(TextBinding.Same(body,(object)part.Bodies.Item(i)))owned=true;
    if(!owned||CatiaTextService.Volume((object)editor,(object)part,body)<=0)throw new Exception("请选择当前零件中有体积的 Body");
    if(_last!=null)throw new Exception("已有本次刻字结果，请关闭并重新打开窗口以切换目标");
    _app=app;_part=part;_editor=editor;_body=body;_plane=null;_binding=null;
    _targetLabel.Text="目标："+Convert.ToString(((dynamic)body).Name);_planeLabel.Text="请重新选择平面";Log(_targetLabel.Text);
   });}
   void PickPlane(){RunSelection(delegate {
    if(_body==null)throw new Exception("请先选择目标实体");EnsurePart();
    object plane=Select(_app,new object[]{"Face","Plane","HybridShape"},"请选择平面型面或参考平面",true);
    var binding=new TextBinding(_app,_editor,_part,_body,plane);binding.OrientFromCurrentView();binding.CenterOnTargetPlane();_plane=plane;_binding=binding;_reverse.Checked=false;
    _planeLabel.Text="平面原点："+binding.Axis[0].ToString("F2")+", "+binding.Axis[1].ToString("F2")+", "+binding.Axis[2].ToString("F2")+" mm";
    Log("已按当前视图定向并正视刻字面；可调用原生Point建点。方向固定在模型中，后续转动视图不改变文字。");
   });}
   void EnsurePart(){object part=ThisApplication.R11GetPart(ThisApplication.R11App());if(!TextBinding.Same(_part,part))throw new Exception("活动零件已切换，请重新打开刻字窗口");}
   void CenterPosition(){try{if(_binding==null)throw new Exception("请先选择目标和平面");EnsurePart();_binding.CenterOnTargetPlane();_binding.PositionPoint=null;_x.Value=0;_y.Value=0;_planeLabel.Text="定位：面中心投影 · 可再选点或新建点";Log("已定位到面中心；孔洞或窄面请用3D预览确认");}catch(Exception ex){Log(ex.Message);}}
   void CreatePositionPoint(double u,double v){EnsurePart();CatiaTextService.CreatePositionPoint(_binding,u,v);_x.Value=0;_y.Value=0;_planeLabel.Text="已新建定位点："+_binding.Axis[0].ToString("F2")+", "+_binding.Axis[1].ToString("F2")+", "+_binding.Axis[2].ToString("F2");Log(_planeLabel.Text+" mm；点保存在独立 BT_定位 几何集中");}
   void NewPointDialog(){if(_binding==null){Log("请先选择目标实体和刻字平面");return;}if(_busy)return;
    NativePointSession session=null;Form helper=null;bool adopted=false;
    try{
     EnsurePart();Hide();ThisApplication.R11BringCatiaFront();session=CatiaTextService.BeginNativePoint(_binding);_busy=true;_settings.Enabled=false;_actions.Enabled=false;
     helper=new Form{Text="原生Point定位",ClientSize=new Size(390,155),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.Manual,Location=new Point(Screen.PrimaryScreen.WorkingArea.Right-420,80),TopMost=true,BackColor=Bg,ForeColor=Fg,Font=Font};
     var grid=Grid(1);grid.Padding=new Padding(12);helper.Controls.Add(grid);grid.Controls.Add(Label("在CATIA原生Point中选位置并点OK。\r\n完成后点下方按钮采用该点。",9,false),0,0);
     var finish=Button("已完成Point，采用并返回",delegate{try{CatiaTextService.CompleteNativePoint(session);adopted=true;_x.Value=0;_y.Value=0;_planeLabel.Text="已关联原生定位点 · 移动点后CATIA更新文字";Log(_planeLabel.Text);helper.Close();}catch(Exception e){ReportFailure("采用原生定位点",e);MessageBox.Show(helper,e.Message,"尚未完成Point");}},false);finish.Dock=DockStyle.Fill;grid.Controls.Add(finish,0,1);
     var cancel=Button("已取消Point，返回",delegate{helper.Close();},false);cancel.Dock=DockStyle.Fill;grid.Controls.Add(cancel,0,2);
     helper.FormClosed+=delegate{try{if(!adopted)CatiaTextService.CancelNativePoint(session);}catch(Exception e){Log(e.Message);}finally{_busy=false;_settings.Enabled=true;_actions.Enabled=true;Show();Activate();}};helper.Show();
    }catch(Exception e){_busy=false;_settings.Enabled=true;_actions.Enabled=true;ReportFailure("启动原生Point",e);Show();Activate();}
   }
   void PickPoint(){RunSelection(delegate {
    if(_binding==null)throw new Exception("请先选择刻字平面");EnsurePart();
    object point=Select(_app,new object[]{"Point","Vertex"},"选择位于刻字平面上的定位点或顶点",true);
    dynamic m=((dynamic)_editor).GetService("MeasurableService").GetMeasurable(point,(short)8);object xx=0.0,yy=0.0,zz=0.0;m.GetPoint(out xx,out yy,out zz);
    double[] q={Convert.ToDouble(xx),Convert.ToDouble(yy),Convert.ToDouble(zz)};double[] a=_binding.Axis;
    double nx=a[4]*a[8]-a[5]*a[7],ny=a[5]*a[6]-a[3]*a[8],nz=a[3]*a[7]-a[4]*a[6];
    if(Math.Abs((q[0]-a[0])*nx+(q[1]-a[1])*ny+(q[2]-a[2])*nz)>0.02)throw new Exception("定位点不在刻字平面上");
    for(int i=0;i<3;i++)a[i]=q[i];_x.Value=0;_y.Value=0;_planeLabel.Text="已使用所选点作为文字原点";Log("定位点："+string.Join(",",q)+" mm");
    _binding.UsePositionPoint(point);
   });}
   void Generate(bool preview){if(_busy)return;if(_binding==null){Log("请先选择目标实体和平面");return;}_busy=true;_settings.Enabled=false;_actions.Enabled=false;Cursor=Cursors.WaitCursor;
    try{EnsurePart();TextOptions o=Options();var next=preview?CatiaTextService.CreateWithDirectionFallback(_binding,o,true,Log):CatiaTextService.Rebuild(_binding,o,_last,Log);_reverse.Checked=o.Reverse;
     if(preview){var oldGhost=_ghost;var oldBinding=_ghostBinding;_ghost=next;_ghostBinding=_binding;if(oldGhost!=null)try{CatiaTextService.Delete(oldBinding,oldGhost);}catch(Exception e){Log("旧预览未清除："+e.Message);}}
     else{_last=next;try{ClearGhostInternal();}catch(Exception e){Log("旧预览未清除："+e.Message);}ViewResult();Log("[PASS] 刻字完成，已直接加工所选Body。");}
     _status.Text=preview?"3D 草图预览完成":"生成成功 · "+next.Id;
    }catch(Exception e){ReportFailure(preview?"3D预览":"生成或重建刻字",e);_status.Text=e.Message;}
    finally{_busy=false;_settings.Enabled=true;_actions.Enabled=true;Cursor=Cursors.Default;}}
   void ClearGhostInternal(){if(_ghost!=null){CatiaTextService.Delete(_ghostBinding,_ghost);_ghost=null;_ghostBinding=null;}}
   void ClearGhost(){try{ClearGhostInternal();Log("已清除本次3D预览");}catch(Exception e){Log(e.Message);}}
   void ViewResult(){if(_last==null){Log("请先生成刻字结果");return;}try{EnsurePart();dynamic selection=((dynamic)_editor).Selection;selection.Clear();selection.Add(_last.Support);selection.Add(_last.Sketch);selection.VisProperties.SetShow(1);selection.Clear();selection.Add(_last.Body);selection.VisProperties.SetShow(0);Log("已显示所选Body上的刻字；没有创建结果Body。");}catch(Exception e){Log("显示结果失败："+e.Message);}}
   void ReadParameters(){if(_last==null){Log("尚无本次生成结果");return;}try{
    TextOptions o=CatiaTextService.ReadOptions(_last);_text.Text=o.Text;_font.SelectedItem=o.Font;_height.Value=(decimal)o.Height;_fontSize.Value=(decimal)o.Height;_depth.Value=(decimal)o.Depth;_width.Value=(decimal)o.WidthRatio;_spacing.Value=(decimal)o.Spacing;_linegap.Value=(decimal)o.LineGap;_angle.Value=(decimal)o.Angle;_x.Value=(decimal)o.X;_y.Value=(decimal)o.Y;_kind.SelectedIndex=o.Raised?1:0;_mirror.Checked=o.Mirror;_reverse.Checked=o.Reverse;_anchor.SelectedIndex=o.Anchor;Log("已读取本次 CATIA 参数集，点击生成 / 重建应用");
   }catch(Exception e){Log("参数读取失败："+e.Message);}}
  }
  internal sealed class TextPreview:Panel {
   public ContourData Data;public string Error;
   internal TextPreview(){DoubleBuffered=true;ResizeRedraw=true;}
   protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
    using(var grid=new Pen(Color.FromArgb(30,41,54)))for(int x=0;x<Width;x+=24)g.DrawLine(grid,x,0,x,Height);
    if(Data==null){TextRenderer.DrawText(g,Error??"输入文字以预览",Font,ClientRectangle,ForeColor,TextFormatFlags.WordBreak);return;}
    RectangleF b=Data.Bounds;float left=Math.Min(0,b.Left),bottom=Math.Min(0,b.Top),right=Math.Max(0,b.Right),top=Math.Max(0,b.Bottom);
    float scale=Math.Min((Width-40)/Math.Max(1,right-left),(Height-40)/Math.Max(1,top-bottom));if(scale<=0)return;
    float ox=20-left*scale,oy=Height-20+bottom*scale;
    using(var path=new GraphicsPath(FillMode.Alternate)){
     foreach(var ring in Data.Rings){var pts=new PointF[ring.Length];for(int i=0;i<pts.Length;i++)pts[i]=new PointF(ox+ring[i].X*scale,oy-ring[i].Y*scale);path.AddPolygon(pts);}
     using(var brush=new SolidBrush(Color.FromArgb(68,155,242)))g.FillPath(brush,path);
    }
    using(var axes=new Pen(Color.FromArgb(238,179,81))){g.DrawLine(axes,ox-7,oy,ox+7,oy);g.DrawLine(axes,ox,oy-7,ox,oy+7);}
    TextRenderer.DrawText(g,Data.Rings.Count+" 环 · "+Data.Segments+" 段 · "+Data.Bounds.Width.ToString("F2")+" × "+Data.Bounds.Height.ToString("F2")+" mm",Font,new Point(12,10),ForeColor);
   }
  }
 }
}
