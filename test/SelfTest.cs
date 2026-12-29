// Built together with FloatNotes.cs (see build.ps1 -Test). Works on a throwaway data folder, never on real notes.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class FloatNotes
{
    static int bad;
    static StreamWriter log;
    static void Check(string what, bool ok) { if (!ok) bad++; log.WriteLine((ok ? "ok    " : "FAIL  ") + what); log.Flush(); }

    static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(10); } }

    static void Shot(Form f, string file)
    {
        f.Activate(); f.Refresh(); Pump(350);
        using (var b = new Bitmap(f.Width, f.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(f.Location, Point.Empty, f.Size); b.Save(file); }
    }

    // the English screenshots used in the README
    static void EnglishShots(string data, string shots)
    {
        Theme.T = Theme.Dark;
        var f = new FloatNotes(data); f.Show(); Pump(400);
        Check("English is the default", !L.Bangla);
        f.Bounds = new Rectangle(100, 80, Ui.S(520), Ui.S(600));
        f.NewNote(); f.RenameTo("River story");
        f.box.InsertPlain("River story\nOpen on the old bridge at dawn\nIntroduce the boatman\nAdd drone footage of the river here.\nEnd with one quiet question.\n\nবাংলা লেখাও ঠিকঠাক দেখায়।");
        f.box.Select(0, 0); f.ToggleHeading();
        int a = f.box.Text.IndexOf("Open"), b = f.box.Text.IndexOf("boatman"), hi = f.box.Text.IndexOf("Add drone");
        f.box.Select(a, b - a); f.ToggleList(PFN_ARABIC);
        f.box.Select(hi, 0); f.Highlight(HiColors[0]);
        f.box.Select(f.box.Text.IndexOf("End"), 3); f.ToggleChar(CFM_BOLD);
        f.box.Select(f.box.TextLength, 0); Pump(2200);
        Shot(f, Path.Combine(shots, "en-dark.png"));
        f.SwitchTheme(); f.ToggleSide(); f.ShowFind(); f.findBox.Text = "river"; f.FindNext(true); f.FindInfo(); Pump(300);
        Shot(f, Path.Combine(shots, "en-light.png"));
        f.HideFind();
        string script = string.Join("\n\n", Enumerable.Repeat("The story of the old town begins long ago, when people gathered by the river every evening. Read this part a little slowly.", 6).ToArray());
        using (var p = new Prompter(script, 130, Ui.S(52), Screen.PrimaryScreen.Bounds)) { p.Show(); Pump(3900); Shot(p, Path.Combine(shots, "en-prompter.png")); }
        f.Close();
    }

    // args: empty data folder, folder for screenshots, optional copy of a real version 1 note
    internal static int RunTest(string[] a)
    {
        string data = a[0], shots = a[1];
        log = new StreamWriter(Path.Combine(shots, "log.txt"), false, new UTF8Encoding(false));
        Prepare();
        Application.ThreadException += (s, e) => Check("no exception: " + e.Exception, false);
        try
        {
            string oldText = null;
            if (a.Length > 2)
            {
                Directory.CreateDirectory(data); File.Copy(a[2], Path.Combine(data, "notes.rtf"));
                using (var r = new RichBox()) { r.LoadFile(a[2]); oldText = r.Text; }
            }
            var f = new FloatNotes(data); f.Show(); Pump(500);
            if (oldText != null) { Check("version 1 note opens with the same text", f.box.Text == oldText); Check("opening does not mark it changed", !f.dirty); }

            f.NewNote(); f.RenameTo("নদীর গল্প");
            f.box.InsertPlain("নদীর গল্প\nপ্রথম পয়েন্ট স্ক্রিপ্ট\nদ্বিতীয় পয়েন্ট ক্ষমা\nকৃষ্ণ উজ্জ্বল সন্ধ্যা র‍্যাব। এই লাইনে ফুটেজ বসবে।\nশেষ লাইন।");
            f.box.Select(0, 0); f.ToggleHeading(); Check("heading on", IsHeading(f.GetChar()));
            int two = f.box.Text.IndexOf("প্রথম"), three = f.box.Text.IndexOf("ক্ষমা"), hi = f.box.Text.IndexOf("কৃষ্ণ");
            f.box.Select(two, three - two); f.ToggleList(PFN_ARABIC); Check("numbered list", f.CurrentList() == PFN_ARABIC);
            f.box.Select(hi, 0); f.Highlight(HiColors[0]);
            f.box.Select(f.box.Text.IndexOf("শেষ"), 3); f.ToggleChar(CFM_BOLD); Check("bold", Has(f.GetChar(), CFM_BOLD) && !IsHeading(f.GetChar()));
            f.box.Select(f.box.TextLength, 0);
            string text = f.box.Text; f.SwitchLanguage(); Pump(2200);
            Check("autosave ran", !f.dirty && !f.saveFailed);
            string raw = File.ReadAllText(f.current, Encoding.Default);
            Check("file stores text as black", raw.Contains("\\red0\\green0\\blue0") && !raw.Contains("\\red232"));
            Shot(f, Path.Combine(shots, "bangla.png"));
            f.SwitchLanguage(); Pump(200); Check("language switch keeps text", f.box.Text == text && !L.Bangla);

            f.SwitchTheme(); f.ToggleSide(); Pump(200); Check("theme keeps text", f.box.Text == text);
            f.box.Select(hi + 2, 0); var cf = f.GetChar();
            Check("theme keeps highlight", cf.crBackColor == ColorTranslator.ToWin32(HiColors[0]) && cf.crTextColor == ColorTranslator.ToWin32(HiInk));
            f.box.Select(two + 2, 0); Check("theme recolours text", f.GetChar().crTextColor == ColorTranslator.ToWin32(Theme.Light.Fg));

            // find: "য়" typed as one code point must match the two-code-point spelling
            f.ShowFind(); f.findBox.Text = "প\u09DFেন্ট"; int n1 = f.Matches().Count; f.findBox.Text = "প\u09AF\u09BCেন্ট"; int n2 = f.Matches().Count;
            Check("find both spellings (" + n1 + "," + n2 + ")", n1 == 2 && n2 == 2);
            f.box.Select(0, 0); f.FindNext(true); f.FindInfo(); Check("find selects a match", f.box.SelectionStart > two && f.box.SelectionLength > 0);
            Shot(f, Path.Combine(shots, "2-light.png"));
            f.replBox.Text = "ধাপ"; f.ReplaceAll(); f.Save();
            Check("replace all", f.box.Text.Split(new[] { "ধাপ" }, StringSplitOptions.None).Length == 3 && f.Matches().Count == 0);
            f.box.Select(f.box.Text.IndexOf("ধাপ"), 0); Check("replace keeps list", f.CurrentList() == PFN_ARABIC);
            f.HideFind();

            // versions
            var v = f.Versions(f.current); Check("a version was kept (" + v.Count + ")", v.Count >= 1);
            Pump(1100); f.box.SelectAll(); f.box.InsertPlain(""); f.MarkDirty(); f.Save(); Check("note emptied", f.box.TextLength == 0);
            v = f.Versions(f.current);
            f.ShowRtf(File.ReadAllText(v[0], Encoding.Default)); Check("big deletion kept the full text", f.box.Text.Contains("ধাপ") && f.box.Text.Contains("শেষ"));
            using (var h = f.HistoryForm(v, delegate { })) { h.StartPosition = FormStartPosition.CenterScreen; h.Show(f); Pump(300); Shot(h, Path.Combine(shots, "3-history.png")); }
            f.Restore(v[0]); Check("restore", f.box.Text.Contains("ধাপ"));

            // several notes
            string first = f.current, keep = f.box.Text; f.NewNote(); f.box.InsertPlain("দ্বিতীয় নোট"); f.OpenNote(first); Check("switching notes keeps text", f.box.Text == keep);
            string other = f.list.Items.Cast<string>().First(p => p != first && !p.EndsWith("notes.rtf")); f.OpenNote(other); Check("second note saved on switch", f.box.Text == "দ্বিতীয় নোট");
            f.OpenNote(first); f.RenameTo("গল্প: নতুন/নাম"); Check("rename cleans name", File.Exists(f.current) && !File.Exists(first)); Check("versions follow rename", f.Versions(f.current).Count >= 1);

            // damaged list state and import
            string txt = Path.Combine(shots, "import.txt"); File.WriteAllText(txt, "বাংলা এক\r\nদুই", Encoding.UTF8); f.ImportFile(txt); Check("import txt", f.box.Text == "বাংলা এক\nদুই");
            string wr = Path.Combine(shots, "word.rtf"); File.WriteAllText(wr, "{\\rtf1\\ansi{\\fonttbl{\\f0 Times New Roman;}}\\f0\\fs24 plain {\\b bold}\\par}"); f.ImportFile(wr);
            f.box.Select(1, 0); Check("import rtf uses our colour", f.GetChar().crTextColor == ColorTranslator.ToWin32(Theme.T.Fg)); f.box.Select(8, 0); Check("import rtf keeps bold", Has(f.GetChar(), CFM_BOLD));

            // heading, then Enter, goes back to body text
            f.NewNote(); f.box.InsertPlain("শিরোনাম"); f.ToggleHeading(); f.box.Select(f.box.TextLength, 0); f.box.Focus();
            f.HandleKey(new KeyEventArgs(Keys.Enter)); f.box.InsertPlain("\n"); Pump(100); f.box.InsertPlain("লেখা"); f.box.Select(f.box.TextLength, 0);
            Check("Enter after heading gives body text", !IsHeading(f.GetChar()) && f.GetChar().yHeight == BodyPt * 20);
            Check("word count", Bn.Words("আমি বাংলায় লিখি । - ২০২৬") == 4); Check("duration in English", Bn.Duration(420, 130) == "3 min 14 sec");
            f.SwitchLanguage(); Check("duration in Bangla", Bn.Duration(420, 130) == "৩ মিনিট ১৪ সেকেন্ড");

            // zoom, position and settings survive a restart
            f.box.Select(0, 0); f.ChangeSize(1); f.ChangeSize(1); var where = new Rectangle(120, 90, 760, 560); f.Bounds = where; string open = f.current; f.Close(); Pump(200);
            var g2 = new FloatNotes(data); g2.Show(); Pump(400);
            Check("window place remembered " + g2.Bounds, g2.Bounds == where); Check("theme remembered", !Theme.T.IsDark); Check("list remembered", g2.side.Visible);
            Check("last note reopened", g2.current == open); Check("zoom remembered", Math.Abs(g2.box.ZoomFactor - 1.2f) < 0.02);

            var m = g2.MoreMenu(); m.Show(g2.bMore, new Point(g2.bMore.Width - m.PreferredSize.Width, g2.bMore.Height)); Pump(200); Shot(g2, Path.Combine(shots, "4-menu.png")); m.Close();
            string script = string.Join("\n\n", Enumerable.Repeat("১. পুরোনো শহরের গল্পটা শুরু হয় অনেক আগে, যখন কৃষ্ণ সন্ধ্যায় নদীর পাড়ে মানুষ জড়ো হতো। স্ক্রিপ্টের এই অংশটা একটু ধীরে পড়তে হবে।", 6).ToArray());
            using (var p = new Prompter(script, 130, Ui.S(56), Screen.PrimaryScreen.Bounds))
            {
                p.Show(); Pump(3900); Shot(p, Path.Combine(shots, "5-prompter.png"));
                p.Seek(0.4); Shot(p, Path.Combine(shots, "6-prompter-mid.png"));
            }
            g2.Close();
            EnglishShots(data + "-en", shots);
        }
        catch (Exception ex) { Check("no exception: " + ex, false); }
        log.WriteLine(bad == 0 ? "ALL OK" : bad + " FAILED"); log.Close();
        return bad;
    }
}

static class SelfTest { [STAThread] static int Main(string[] a) { return FloatNotes.RunTest(a); } }
