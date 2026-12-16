package main
import("strings";"testing")
func TestGlassPaletteR27(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{`var top=new GlassCard`,`var composer=new GlassCard`,`var frame=new GlassCard`,`modeLabel=new GlassStatus`,`((GlassStatus)modeLabel).Active=active&&!BuiltInMode()`,`LinearGradientBrush`,`Color.FromArgb(74,222,128)`,`modeTip.SetToolTip`,`picture.SetPlan(data)`,`vp.Locked=true`}{if !strings.Contains(s,v){t.Fatal("missing",v)}}
}

func TestGlassHeaderR30(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{`GlassHeader.Arrange(top,modeLabel,clearFeed,settings)`,`SizeType.Absolute,10`,`header.Controls.Add(settings,3,0)`,`newChat.Dock=DockStyle.Fill`}{if !strings.Contains(s,v){t.Fatal("missing header spacing",v)}}
}

func TestLocalBlockR33Dispatch(t *testing.T){
 s:=string(paletteSource)
 for _,v:=range []string{`if(TryLocalBlockInventory())return;try{Busy(true);target=Context();StartRevisionWatch(target);`,`DrawingAudit.CountModelBlocks(doc,selected)`,`case "thống kê block trong bản vẽ"`,`case "thống kê block vùng chọn"`,`conversation.Clear();Say(report)`}{if !strings.Contains(s,v){t.Fatal("missing local block route",v)}}
}

func TestGlassDockR34(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`GlassPaletteLayout.Configure(root)`,`SizeType.Absolute,234`,`GlassPaletteLayout.ConfigureComposer(composer)`,`Add(requestScroll,prompt)`,`composer.Controls.Add(plan,0,1)`,`GlassPaletteLayout.ConfigureSettings(shell)`,`shell.Controls.Remove(closeSettings)`}{if !strings.Contains(s,v){t.Fatal("missing layout guard",v)}}}

func TestLocalReadR35(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`DrawingAudit.ReadModelSummary(doc,scope,selected)`,`case "phân tích bản vẽ này"`,`case "tính diện tích vùng này"`,`case "tính chiều dài vùng chọn"`,`LocalBlockQuery.IsSelected(scope)`,`class LocalReadStats`}{if !strings.Contains(s,v){t.Fatal("missing local read",v)}}}

func TestAttachmentInputR36(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`AttachmentInput.Arrange(attachmentRow,attachButton,attachmentLabel,removeAttachment,voiceButton,readButton)`,`WireAttachmentInput(prompt);WireAttachmentInput(status)`,`Keys.V&&TryPasteAttachment()`,`control.DragDrop+=`,`paths.Length!=1`,`AttachmentInput.EncodePng(image,out w,out h)`,`stream.Length<=1048576`,`Xác nhận gửi tệp`}{if !strings.Contains(s,v){t.Fatal("missing attachment route",v)}}}

func TestResizablePaletteR37(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`root.Controls.Add(composer,0,3)`,`root.Controls.Add(grip,0,2)`,`GlassPaletteLayout.BindResize(root,grip)`,`GlassPaletteLayout.ConfigureRequest(requestScroll,prompt)`,`ClampComposerHeight`,`ResizeRequested(delta)`,`ResetRequested()`,`text.Dock=DockStyle.Fill`}{if !strings.Contains(s,v){t.Fatal("missing resize route",v)}}}

func TestVoiceTypingR38(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`voiceButton=Button("Nói",false)`,`ToggleVoiceDraft()`,`VoiceTyping.EnterSends(voiceDraft`,`voiceDraft=true;UpdateVoiceUi()`,`VoiceTyping.TryOpen(prompt)`,`GetFocus()==text.Handle`,`CanLaunch(text.Focused`,`var chord=Chord();uint sent=SendInput`,`ReleasePartial(sent)`,`MessageBoxDefaultButton.Button2`}{if !strings.Contains(s,v){t.Fatal("missing voice guard",v)}}}

func TestReadAloudR39(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`readButton=Button("Đọc",false)`,`ReadLatestAnswer()`,`ReadAloudText.Prepare(Redact(answer??""))`,`if(!hasAttachment&&!inspectSelection&&provider.Text!="Demo")RememberReadableAnswer`,`Task.Run(()=>legacy?ReadAloudText.Speak(text,cancel.Token):LocalVoice.Speak(text,cancel.Token))`,`legacy.GetInstalledVoices()`,`synth.SpeakAsync(text)`,`synth.SpeakAsyncCancelAll()`,`StopReadAloud(true);InvalidatePlan()`,`DocumentActivated-=ReadDocumentChanged`,`readCancellation!=null)return;`}{if !strings.Contains(s,v){t.Fatal("missing read aloud guard",v)}}}

func TestVoiceTurnR40(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`DraftCheck("Tự đọc phản hồi sau lượt nói đã xác nhận",false)`,`if(spoken&&!ConfirmVoiceTurn())return;`,`voiceDraftDoc=AcApp.DocumentManager.MdiActiveDocument;voiceDraft=true;`,`String.Equals(draft,prompt.Text,StringComparison.Ordinal)`,`voiceTicket=voiceTurns.Arm(spoken&&autoReadVoice.Checked)`,`voiceTurns.Take(voiceTicket,voiceReplyReady&&autoReadVoice.Checked&&readCancellation==null`,`voiceTurns.Invalidate();if(voiceDraft)voiceDraftDoc=null;`,`voiceContextDoc=e.Document;StopReadAloud(true)`,`plan.Text=voiceDraft?"Gửi yêu cầu"`}{if !strings.Contains(s,v){t.Fatal("missing voice turn guard",v)}}}

func TestNamedBlockR41(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`BlockNameQuery.Parse(prompt.Text)`,`DrawingAudit.CountModelBlocks(doc,selected,filter)`,`term=="nắp thăm trần"`,`public bool Matches(string actual)`,`StringComparison.OrdinalIgnoreCase`,`"access panel"`}{if !strings.Contains(s,v){t.Fatal("missing named block route",v)}}}

func TestVoiceAndCornersR45(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`palette.KeepFocus=value`,`await Task.Delay(180)`,`requestedDoc,AcApp.DocumentManager.MdiActiveDocument`,`Thử giọng đọc`,`ms-settings:privacy-microphone`,`ms-settings:speech`,`SpeakOneCore(text,cancel)`,`SynthesizeTextToStreamAsync`,`-EncodedCommand `,`process.StandardInput.WriteLine(Convert.ToBase64String`,`RoundedSurface.PaintParent(this,e,BackColor,InvokePaintBackground)`,`RoundedSurface.CardDiameter*g.DpiX/96f`,`RoundedSurface.ButtonDiameter*e.Graphics.DpiX/96f`}{if !strings.Contains(s,v){t.Fatal("missing R45 guard",v)}}}

func TestLayerMeasureR48(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`LayerMeasureQuery.Parse(prompt.Text)`,`layerQuery==null&&LocalBlockQuery.IsSelected(scope)`,`DrawingAudit.ReadModelSummary(doc,scope,false,layerQuery.Name,layerQuery.HatchOnly)`,`class LayerMeasureQuery`}{if !strings.Contains(s,v){t.Fatal("missing layer route",v)}}}

func TestCompactUiR51(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`attachmentLabel.Text=has?attachmentName+" · chờ gửi":""`,`attachmentLabel.Visible=has`,`Ctrl+V / kéo thả ảnh`,`CardDiameter=12f,ButtonDiameter=10f`,`e.Graphics.TranslateTransform(-child.Left,-child.Top)`}{if !strings.Contains(s,v){t.Fatal("missing UI contract",v)}}
 if strings.Contains(s,`attachmentLabel=Label("Ctrl+V / kéo thả ảnh")`){t.Fatal("persistent help text")}}

func TestLocalVoiceR52Route(t *testing.T){s:=string(paletteSource);for _,v:=range []string{`DraftCheck("Dùng giọng nói Windows (tùy chọn cũ)",false)`,`await ToggleLocalVoice()`,`LocalVoice.Listen(finish,cancel.Token`,`LocalVoice.Speak(text,cancel.Token)`,`if(busy||localVoiceCancel!=null)return;`,`String.Equals(displayed,prompt.Text,StringComparison.Ordinal)`,`if(current()&&!finish.IsSet){displayed=text;prompt.Text=text;`,`if(!accepted&&!IsDisposed&&String.Equals(displayed,prompt.Text,StringComparison.Ordinal))prompt.Text=original`}{if !strings.Contains(s,v){t.Fatal("missing local voice guard",v)}}}
