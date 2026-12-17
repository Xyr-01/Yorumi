using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Tests{
    static void PickerTests(){
        var app=Isolated();
        app.db.OfflineHints=app.db.OfflineCovers=true;
        app.win.WindowState=WindowState.Normal;app.win.ShowInTaskbar=false;app.win.ShowActivated=false;app.win.Opacity=0;
        app.win.Width=1000;app.win.Height=650;app.win.Show();
        var choices=app.UI<DataGrid>("SubjectChoices");
        var layer=app.UI<Grid>("SubjectLayer");
        var mask=app.UI<Grid>("SubjectMask");
        var sheet=app.UI<Border>("SubjectSheet");
        var query=app.UI<TextBox>("SubjectQuery");
        var name=app.UI<TextBox>("TitleBox");
        var hint=app.UI<TextBlock>("SubjectMessage");
        var hold=new ManualResetEventSlim(false);
        int started=0,canceled=0,finished=0;
        app.findSubjects=(term,book,token)=>{
            if(term=="旧查询"){
                using(token.Register(()=>Interlocked.Increment(ref canceled))){
                    Interlocked.Increment(ref started);
                    hold.Wait(5000);Interlocked.Increment(ref finished);
                }
            }
            if(term=="失败")throw new Exception("network");
            if(term=="无匹配")return new List<Subject>();
            return new List<Subject>{new Subject{id=term=="旧查询"?11:22,name_cn=term+" 第二季",name="Sky S2",eps=12,platform="TV",date="2026-01-01"}};
        };
        try{
            name.Text="旧查询";app.win.UpdateLayout();Press(app,"Picker");
            Assert(layer.IsVisible && !app.UI<Grid>("Workspace").IsHitTestVisible && hint.IsVisible &&
                !app.UI<Button>("SubjectUse").IsEnabled,"picker gives immediate feedback and isolates input before the response");
            if(SystemParameters.ClientAreaAnimation){
                var shape=mask.Clip as RectangleGeometry;
                var origin=app.UI<Border>("QuerySeason");
                var p=origin.TranslatePoint(new Point(),app.UI<DockPanel>("Shell"));
                Assert(shape!=null && (shape.Rect.Location-p).Length<1 && sheet.Opacity==0,
                    "subject sheet grows from the real season field without a full-size flash");
            }
            WaitFor(()=>Volatile.Read(ref started)==1,3);
            query.Text="星河";Press(app,"SubjectFind");
            WaitFor(()=>choices.Items.Count==1,3);
            Assert(canceled==1 && ((Subject)choices.Items[0]).id==22 && !hint.IsVisible,"changing a keyword aborts the obsolete request");
            hold.Set();
            WaitFor(()=>Volatile.Read(ref finished)==1 && mask.Clip==null,3);
            Assert(finished==1 && ((Subject)choices.Items[0]).id==22 && mask.Clip==null && sheet.Opacity==1,
                "late results cannot replace a new query, the sheet settles at full clarity");
            foreach(int option in new[]{2,1,2}){
                app.UI<ComboBox>("ThemeMode").SelectedIndex=option;app.win.UpdateLayout();
                Assert(sheet.Background==app.win.Resources["Card"] && choices.Background==sheet.Background &&
                    choices.Foreground==app.win.Resources["Ink"] && sheet.ActualHeight>=460 && sheet.ActualWidth>=780,
                    "picker surface and result colors follow theme in a compact window "+option);
            }
            choices.SelectedIndex=0;query.Text="失败";app.win.UpdateLayout();
            Assert(!app.UI<Button>("SubjectUse").IsEnabled && choices.Items.Count==0 && !app.UI<Button>("SubjectPage").IsEnabled,
                "editing the query retires the old selectable result immediately");
            Press(app,"SubjectFind");WaitFor(()=>hint.Text.Contains("暂时"),3);
            Assert(layer.IsVisible && hint.Text.Contains("暂时") && name.Text=="旧查询","failed lookup stays in the sheet and retains the original search");
            query.Text="无匹配";Press(app,"SubjectFind");WaitFor(()=>hint.Text.Contains("没有找到"),2);
            Assert(hint.Text.Contains("没有找到") && choices.Items.Count==0,"empty search remains editable without a blank grid");
            query.Text="星河";Press(app,"SubjectFind");WaitFor(()=>choices.Items.Count==1,3);
            choices.SelectedIndex=0;Press(app,"SubjectUse");
            Assert(app.Input().SubjectId==22 && app.Input().Total==12 && app.Input().Number=="2" && app.UI<Grid>("Workspace").IsHitTestVisible,
                "a confirmed selection restores input and preserves season, total and identity");
            Press(app,"Picker");app.win.UpdateLayout();
            Assert(layer.IsVisible && layer.IsHitTestVisible && sheet.ActualHeight>0,"immediate reopen interrupts dismissal cleanly");
            hold.Reset();query.Text="旧查询";Press(app,"SubjectFind");WaitFor(()=>Volatile.Read(ref started)==2,3);
            Press(app,"SubjectClose");hold.Set();
            WaitFor(()=>Volatile.Read(ref finished)==2 && !layer.IsVisible,3);
            Assert(!layer.IsVisible && canceled==2 && choices.ItemsSource==null && app.Input().SubjectId==22 && mask.Clip==null,
                "canceling a pending request cannot reopen the sheet or alter user input");
            app.db.ReduceMotion=true;
            Press(app,"Picker");Assert(mask.Clip==null && layer.IsVisible && sheet.Opacity==1,"reduced motion opens the sheet immediately");
            Press(app,"SubjectClose");Assert(!layer.IsVisible && app.UI<Grid>("Workspace").IsHitTestVisible,"reduced motion closes and restores interaction immediately");
        }finally{hold.Set();app.win.Close();}
    }
}
