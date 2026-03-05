
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

using System;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Mlf
{
    public class DisplayScoreMatrix
    {
        [JsonPropertyName("title")] 
        public string Title { get; set; } = "";
        
        [JsonPropertyName("composer")] 
        public string Composer { get; set; } = "";
        
        [JsonPropertyName("measures")] 
        public List<IMeasureElement> Measures { get; set; } = new();

        [JsonPropertyName("staff_names")] 
        public List<string> StaffNames { get; set; } = new();
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(DisplayMeasure), "measure")]
    [JsonDerivedType(typeof(TimeSignature), "timesig")]
    public interface IMeasureElement
    {
        public abstract IMeasureElement? Previous { get; set; }
        public abstract IMeasureElement? Next { get; set; }
    }

    public class TimeSignature : IMeasureElement
    {
        [JsonPropertyName("numerator")] 
        public int Numerator { get; set; }

        [JsonPropertyName("denominator")] 
        public int Denominator { get; set; }
        
        public IMeasureElement? Previous { get; set; }
        public IMeasureElement? Next { get; set; }

        public override string ToString()
            => $"{Numerator}/{Denominator}";
    }

    public class Barline
    {
        [JsonPropertyName("text")]
        public required string Text { get; set; }
    }

    public class DisplayMeasure : IMeasureElement
    {
        [JsonPropertyName("index")] 
        public int Index { get; set; }

        [JsonPropertyName("denominator")] 
        public int Denominator { get; set; }

        [JsonPropertyName("duration")] 
        public int Duration { get; set; }

        [JsonPropertyName("position")] 
        public int Position { get; set; }

        [JsonPropertyName("time_signature")] 
        public required TimeSignature TimeSignature { get; set; }
        
        [JsonPropertyName("barline")]
        public required Barline Barline { get; set; }
        
        public IMeasureElement? Previous { get; set; }
        public IMeasureElement? Next { get; set; }

        [JsonPropertyName("items")]
        public Dictionary<string, List<DisplayItem>> Items { get; set; }
            = new();
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(DisplaySyllable), "syllable")]
    [JsonDerivedType(typeof(DisplayRest), "rest")]
    [JsonDerivedType(typeof(DisplaySustain), "sustain")]
    [JsonDerivedType(typeof(DisplayExpression), "expression")]
    public abstract class DisplayItem
    {
        [JsonPropertyName("denominator")] 
        public int Denominator { get; set; }

        [JsonPropertyName("position")] 
        public int Position { get; set; }

        [JsonPropertyName("duration")] 
        public int Duration { get; set; }
    }

    public class DisplaySyllable : DisplayItem
    {
        [JsonPropertyName("text")] 
        public string Text { get; set; } = "";

        [JsonPropertyName("hyphen")] 
        public bool Hyphen { get; set; }

        public override string ToString()
            => Hyphen ? $"{Text}-" : Text;
    }
    
    public class DisplaySustain : DisplayItem
    {
        public override string ToString() => "Sustain()";
    }

    public class DisplayRest : DisplayItem
    {
        public override string ToString()
            => $"Rest({Duration}/{Denominator})";
    }

    public class DisplayExpression : DisplayItem
    {
        [JsonPropertyName("text")] 
        public string Text { get; set; } = "";

        public override string ToString()
            => $"<{Text}>";
    }
    
    public class PythonWorker : IDisposable
    {
        private Process? process;
        private StreamWriter? stdin;
        private StreamReader? stdout;
    
        public PythonWorker(string python_path, string script)
        {
            if (System.IO.File.Exists(script))
                System.IO.File.Delete(script);

            System.IO.FileStream file = File.Open(script, FileMode.Create);
            StreamWriter writer = new StreamWriter(file);
            
            writer.WriteLine(
                "import pymlf\n" +
                "while True:\n" +
                "    input_file_name = input()\n" +
                "    if input_file_name == '/exit':\n" +
                "        break\n" +
                "    try:\n" +
                "        with open(input_file_name, 'r') as f:\n" +
                "            cont = f.read()\n" +
                "        jstr = pymlf.parse_json(cont)\n" +
                "        print(jstr, flush = True)\n" +
                "    except Exception as ex:\n" +
                "        import json\n" +
                "        error_message = json.dumps({\n" +
                "            'error': str(ex)\n" +
                "        })\n" +
                "        print('E' + error_message, flush = True)"
            );
            
            writer.Flush();
            writer.Close();
            file.Close();
            
            var psi = new ProcessStartInfo
            {
                FileName = python_path,
                Arguments = script,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
    
            process = Process.Start(psi);
    
            stdin = process?.StandardInput;
            stdout = process?.StandardOutput;
        }
    
        public string ProcessFile(string file)
        {
            stdin?.WriteLine(file);
            stdin?.Flush();
            var line = stdout?.ReadLine();
            return line ?? "E{\"error\": \"communication initialization failed.\"}";
        }
    
        public void Dispose()
        {
            stdin?.WriteLine("exit");
            process?.Kill();
            process?.Dispose();
        }
    }
    

    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            
            this.Closed += (s, e) =>
            {
                if (this.worker != null)
                    this.worker.Dispose();
            };
            
            var json = this.read_mlf(this);
            if (json != null) this.deserialize(json);
        }
        
        private readonly FontFamily serif = Avalonia.Media.FontFamily.Parse("avares://Mlf/Resources/#Edwin");
        private readonly FontFamily music = Avalonia.Media.FontFamily.Parse("avares://Mlf/Resources/#Leipzig");
        private readonly FontFamily number = Avalonia.Media.FontFamily.Parse("avares://Mlf/Resources/#Gonville-13");
        private readonly FontFamily lyrics = Avalonia.Media.FontFamily.Parse("avares://Mlf/Resources/#IBM Plex Sans Light");
        private readonly PythonWorker? worker = new PythonWorker(
            @".\python\python.exe",
            @".\worker.py"
        );

        private void deserialize(string json)
        {
            if (json.StartsWith("E")) return;

            var matrix = JsonSerializer.Deserialize<DisplayScoreMatrix>(json);
            if (matrix == null) return;
            
            // build up linked measure list
            for (int i = 0; i < matrix.Measures.Count; i++)
            {
                if (i == 0) matrix.Measures[i].Previous = null;
                else matrix.Measures[i].Previous = matrix.Measures[i - 1];

                if (i == matrix.Measures.Count - 1) matrix.Measures[i].Next = null;
                else matrix.Measures[i].Next = matrix.Measures[i + 1];
            }
            
            this.build_matrix(matrix, this.Displayer);
            this.Title = $"{matrix.Title} - {matrix.Composer}";
            this.Heading.Content = matrix.Title;
            this.SubHeading.Content = matrix.Composer;
        }

        private async Task<string?> read_json_async(Window parent)
        {
            var files = await parent.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Select JSON",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("JSON File")
                        {
                            Patterns = new[] { "*.json" },
                            MimeTypes = new[] { "application/json" }
                        }
                    }
                });

            if (files.Count == 0) return null;
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync();
        }
        
        public string? read_json(Window parent)
        {
            var files = parent.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Select JSON",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("JSON File")
                        {
                            Patterns = new[] { "*.json" },
                            MimeTypes = new[] { "application/json" }
                        }
                    }
                }).Result;

            if (files.Count == 0) return null;
            using var stream = files[0].OpenReadAsync().Result;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        public string? read_mlf(Window parent)
        {
            var files = parent.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Select MLF",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Multi-part Lyrics")
                            { Patterns = new[] { "*.mlf" } }
                    }
                }).Result;

            if (files.Count == 0) return null;
            return this.worker!.ProcessFile(files[0].Path.AbsolutePath);
        }

        private int get_row_index(DisplayScoreMatrix matrix, string name)
        {
            if (name == ".global")
                return 0;
            
            int index = matrix.StaffNames.IndexOf(name);
            return index * 2 + 2;
        }

        private StackPanel make_timesig(int nom, int denom)
        {
            StackPanel stack = new StackPanel();
            TextBlock lower = new TextBlock();
            lower.Text = denom.ToString();
            lower.FontFamily = this.number;
            lower.Height = 20;
            lower.Margin = new Thickness(0, 4, 0, -4);
            lower.Padding = new Thickness(20, -12, 20, 12);
            lower.FontSize = 40;
            
            TextBlock upper = new TextBlock();
            upper.Text = nom.ToString();
            upper.FontFamily = this.number;
            upper.Height = 20;
            upper.Margin = new Thickness(0, 8, 0, -8);
            upper.Padding = new Thickness(20, -12, 20, 12);
            upper.FontSize = 40;

            stack.Orientation = Orientation.Vertical;
            stack.Children.Add(upper);
            stack.Children.Add(lower);
            return stack;
        }
        
        private StackPanel make_barline_rest(int number)
        {
            StackPanel stack = new StackPanel();
            if (number > 1)
            {
                TextBlock left = new TextBlock();
                left.Text = "\ue4ef";
                left.FontFamily = this.music;
                left.Height = 40;
                left.Margin = new Thickness(30, -12, 10, 12);
                left.FontSize = 40;

                TextBlock num = new TextBlock();
                num.Text = number.ToString();
                num.FontFamily = this.number;
                num.Height = 40;
                num.Margin = new Thickness(0, -1, 0, 1);
                num.FontSize = 40;

                TextBlock right = new TextBlock();
                right.Text = "\ue4f1";
                right.FontFamily = this.music;
                right.Height = 40;
                right.Margin = new Thickness(10, -12, 30, 12);
                right.FontSize = 40;
                
                stack.Children.Add(left);
                stack.Children.Add(num);
                stack.Children.Add(right);
            }
            else
            {
                TextBlock r1 = new TextBlock();
                r1.Text = "\ue4f4";
                r1.FontFamily = this.music;
                r1.Height = 40;
                r1.Margin = new Thickness(30, -18, 30, 18);
                r1.FontSize = 40;
                stack.Children.Add(r1);
            }

            stack.Orientation = Orientation.Horizontal;
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            return stack;
        }

        private TextBlock make_expression(string text, bool from_global = false)
        {
            TextBlock lbl = new TextBlock();
            bool is_normal = false;
            if (from_global && text.EndsWith("!"))
                text = text.Substring(0, text.Length - 1);

            switch (text)
            {
                case "f": text = "\ue522"; break;
                case "p": text = "\ue520"; break;
                case "m": text = "\ue521"; break;
                case "r": text = "\ue523"; break;
                case "s": text = "\ue524"; break;
                case "z": text = "\ue525"; break;
                case "n": text = "\ue526"; break;
                case "pppp": text = "\ue529"; break;
                case "ppp": text = "\ue52a"; break;
                case "pp": text = "\ue52b"; break;
                case "mp": text = "\ue52c"; break;
                case "mf": text = "\ue52d"; break;
                case "pf": text = "\ue52e"; break;
                case "ff": text = "\ue52f"; break;
                case "fff": text = "\ue530"; break;
                case "ffff": text = "\ue531"; break;
                case "fp": text = "\ue534"; break;
                case "fz": text = "\ue535"; break;
                case "sf": text = "\ue536"; break;
                case "sfp": text = "\ue537"; break;
                case "sfpp": text = "\ue538"; break;
                case "sfz": text = "\ue539"; break;
                case "sfzp": text = "\ue53a"; break;
                case "sffz": text = "\ue53b"; break;
                case "rf": text = "\ue53c"; break;
                case "rfz": text = "\ue53d"; break;
                case "fer": text = "\ue4c0"; break;
                default: is_normal = true; break;
            }
            
            // abbreviations for normal text.
            // cliche's for musical notation, requires bold
            switch (text)
            {
                case "tutti": text = "TUTTI."; break;
                case "solo": text = "SOLO."; break;
            }
            
            // other marks that requires bold.
            List<string> should_bold = new List<string>()
            {
                "tutti.", "solo.",
                "a tempo", "grave", "largo", "lento", "adagio", "larghetto",
                "moderato", "allegretto", "allegro", "vivace", "presto", "prestissimo"
            };

            bool requires_bold = should_bold.Contains(text.ToLower());
            bool requires_italic = false;
            
            // manual specification of style:
            // <ns:Text Required:sty>, where sty can be 'b', 'bi', 'i'
            if (text.EndsWith(":b"))
            {
                requires_bold = true;
                requires_italic = false;
                text = text.Substring(0, text.Length - 2);
            }
            else if (text.EndsWith(":i"))
            {
                requires_bold = false;
                requires_italic = true;
                text = text.Substring(0, text.Length - 2);
            }
            else if (text.EndsWith(":bi"))
            {
                requires_bold = true;
                requires_italic = true;
                text = text.Substring(0, text.Length - 3);
            }
            
            lbl.Text = text;
            if (!is_normal)
            {
                lbl.FontFamily = this.music;
                lbl.FontSize = 35;
                lbl.Height = 40;
                
                lbl.Margin = new Thickness(0, -15, 0, 0);
                lbl.Padding = new Thickness(20, 5, 10, -5);
            }
            else
            {
                lbl.FontFamily = this.serif;
                lbl.FontSize = 24;
                if (requires_bold) lbl.FontWeight = FontWeight.Bold;
                if (requires_italic) lbl.FontStyle = FontStyle.Italic;
                
                lbl.Margin = new Thickness(0, 5, 0, -5);
                lbl.Padding = new Thickness(17, 5, 10, -5);
            }

            return lbl;
        }
        
        private Grid? make_barline(string level)
        {
            Grid grid = new Grid();
            TextBlock block = new TextBlock();
            // block.Height = 40;
            block.FontSize = 40;
            block.FontFamily = this.music;
            grid.Margin = new Thickness(0, 7, 0, 7);
            block.Margin = new Thickness(0, 4, 0, -4);
            switch (level)
            {
                case "|": // normal
                    block.Text = "\ue030";
                    grid.Children.Add(block);
                    block.Foreground = SolidColorBrush.Parse("#cccccc");
                    return grid;
                
                case "front":
                    block.Text = "\ue033";
                    grid.Children.Add(block);
                    return grid;
                
                case "|||":
                    block.Text = "\ue032";
                    grid.Children.Add(block);
                    return grid;
                
                case "||":
                    block.Text = "\ue031";
                    grid.Children.Add(block);
                    return grid;
                
                case "|:":
                case "||:":
                case "|||:":
                    block.Text = "\ue040";
                    grid.Children.Add(block);
                    return grid;
                
                case ":|":
                case ":||":
                case ":|||":
                    block.Text = "\ue041";
                    grid.Children.Add(block);
                    return grid;
                
                case ":||:":
                    block.Text = "\ue042";
                    grid.Children.Add(block);
                    return grid;
                
                default: return null;
            }
        }

        private TextBlock? make_debug(string text, Grid parent, int row, int column)
        {
            TextBlock blk = new TextBlock();
            blk.FontFamily = this.lyrics;
            blk.FontSize = 11;
            blk.Text = text;
            blk.Foreground =  new SolidColorBrush(Colors.Red);
            blk.Padding = new Thickness(2, 5, 2, 0);
            Grid.SetColumn(blk, column);
            Grid.SetRow(blk, row);
            parent.Children.Add(blk);
            return blk;
        }

        private void build_matrix(DisplayScoreMatrix matrix, Grid grid)
        {
            grid.Children.Clear();

            // each staff line represents a row.
            // first line represent the global expression,
            // last line is for debug use.
            int nrows = matrix.StaffNames.Count * 2 + 2;
            for (int i = 0; i < nrows; i++)
            {
                grid.RowDefinitions.Add(
                    new RowDefinition(GridLength.Auto)
                );
            }

            // each fraction represents a column.
            int ncols = matrix.Measures.Count + 1;
            foreach (var bar in matrix.Measures)
                if (bar is DisplayMeasure measure)
                    ncols += measure.Denominator;
                else if (bar is TimeSignature ts)
                    ncols += 1;

            for (int i = 0; i < ncols; i++)
            {
                grid.ColumnDefinitions.Add(
                    new ColumnDefinition(GridLength.Auto)
                );
            }

#if DEBUG
            int debug_row = matrix.StaffNames.Count * 2 + 1;
            make_debug("P", grid, debug_row, 0);
            int n_bar = 0;
            int n_frac = 1;
            foreach (var bar in matrix.Measures)
            {
                if (bar is DisplayMeasure measure)
                {
                    for (int i = 0; i < measure.Denominator; i++)
                    {
                        make_debug(n_frac.ToString(), grid, debug_row, n_frac);
                        n_frac += 1;
                    }

                    n_bar += 1;
                }
                else if (bar is TimeSignature ts)
                {
                    make_debug("T", grid, debug_row, n_frac);
                    n_frac += 1;
                }

                make_debug("(" + n_bar.ToString() + ")", grid, debug_row, n_frac);
                n_frac += 1;
            }
#endif

            int current_position = 0;
            
            // collect pending rests
            Dictionary<string, (int start, int duration, int bars)> pending_rests =
                new Dictionary<string, (int start, int duration, int bars)>();
            foreach(var staff in matrix.StaffNames)
                pending_rests.Add(staff, (0, 0, 0));

            Barline? barline_memory = null;
            foreach (var bar in matrix.Measures)
            {
                // barline
                for (int i = 2; i < nrows; i += 2)
                {
                    Grid? bline = null;
                    
                    if (current_position == 0)
                    {
                        TextBlock block = new TextBlock();
                        block.FontFamily = Avalonia.Media.FontFamily.Parse("Arial, Helvetica");
                        block.FontSize = 32;
                        block.Text = matrix.StaffNames[(i - 2) / 2];
                        block.TextAlignment = TextAlignment.Right;
                        block.Padding = new Thickness(30, 5, 0, -5);
                        bline = new Grid();
                        bline.Children.Add(block);
                    }
                    
                    // front barline
                    else if (current_position == 2) bline = make_barline("front");

                    if (bline != null)
                    {
                        Grid.SetColumn(bline!, current_position);
                        Grid.SetRow(bline!, i);
                        grid.Children.Add(bline!);
                    }
                }

                current_position += 1;
                
                if (bar is DisplayMeasure measure)
                {
                    foreach (KeyValuePair<string, List<DisplayItem>> pair in measure.Items)
                    {
                        if (pair.Key == ".global")
                        {
                            StackPanel? temp2 = null;
                            foreach (var e in pair.Value)
                            {
                                if (e is DisplayExpression expr)
                                {
                                    if (expr.Duration > 0)
                                    {
                                        var lbl = make_expression(expr.Text, true);
                                        if (temp2 != null)
                                        {
                                            temp2.Children.Add(lbl);
                                            Grid.SetColumn(temp2, current_position + expr.Position);
                                            Grid.SetRow(temp2, 0);
                                            Grid.SetColumnSpan(temp2, expr.Duration);
                                            grid.Children.Add(temp2);
                                            temp2 = null;
                                        }
                                        else
                                        {
                                            Grid.SetColumn(lbl, current_position + expr.Position);
                                            Grid.SetRow(lbl, 0);
                                            Grid.SetColumnSpan(lbl, expr.Duration > 0 ? expr.Duration : 1);
                                            grid.Children.Add(lbl);
                                        }
                                    }
                                    else
                                    {
                                        var lbl = make_expression(expr.Text, true);
                                        temp2 = new StackPanel();
                                        temp2.Orientation = Orientation.Horizontal;
                                        temp2.Children.Add(lbl);
                                    }
                                }
                            }
                        }
                        
                        if (pair.Key.StartsWith("."))
                            continue;

                        int text_row = this.get_row_index(matrix, pair.Key);
                        int expr_row = text_row - 1;
                        List<DisplayItem> expressions = measure.Items["." + pair.Key];
                        List<DisplayItem> items = measure.Items[pair.Key];

                        StackPanel? temp = null;
                        foreach (var e in expressions)
                        {
                            if (e is DisplayExpression expr)
                            {
                                if (expr.Duration > 0)
                                {
                                    var lbl = make_expression(expr.Text, false);
                                    if (temp != null)
                                    {
                                        temp.Children.Add(lbl);
                                        Grid.SetColumn(temp, current_position + expr.Position);
                                        Grid.SetRow(temp, expr_row);
                                        Grid.SetColumnSpan(temp, expr.Duration);
                                        grid.Children.Add(temp);
                                        temp = null;
                                    }
                                    else
                                    {
                                        Grid.SetColumn(lbl, current_position + expr.Position);
                                        Grid.SetRow(lbl, expr_row);
                                        Grid.SetColumnSpan(lbl, expr.Duration > 0 ? expr.Duration : 1);
                                        grid.Children.Add(lbl);
                                    }
                                }
                                else
                                {
                                    var lbl = make_expression(expr.Text, false);
                                    temp = new StackPanel();
                                    temp.Orientation = Orientation.Horizontal;
                                    temp.Children.Add(lbl);
                                }
                            }
                        }

                        foreach (var display in items)
                        {
                            Label lbl = new Label();
                            lbl.Content = "";
                            if (display is DisplaySyllable syll)
                                lbl.Content = syll.Text + (syll.Hyphen ? " \u2013" : "");
                            else if (display is DisplaySustain sus)
                                lbl.Content = "\u2013";
                            else lbl.Content = "";
                            lbl.FontFamily = this.lyrics;
                            lbl.FontSize = 40;
                            lbl.Margin = new Thickness(10, -5, 10, -1);
                            lbl.VerticalAlignment = VerticalAlignment.Center;
                            Grid.SetColumn(lbl, current_position + display.Position);
                            Grid.SetRow(lbl, text_row);
                            Grid.SetColumnSpan(lbl, display.Duration);
                            grid.Children.Add(lbl);
                        }
                        
                        // empty measures
                        if (items.Count == 0)
                        {
                            if (pending_rests[pair.Key].bars > 0)
                            {
                                // append this bar
                                pending_rests[pair.Key] = (
                                    pending_rests[pair.Key].start,
                                    pending_rests[pair.Key].duration + measure.Denominator,
                                    pending_rests[pair.Key].bars + 1
                                );
                            }
                            else
                            {
                                pending_rests[pair.Key] = (
                                    current_position,
                                    measure.Denominator,
                                    1
                                );
                            }
                        }
                        else
                        {
                            // terminate an existing pending rest, and reset record
                            if (pending_rests[pair.Key].bars > 0)
                            {
                                var ctrl = make_barline_rest(pending_rests[pair.Key].bars);
                                Grid.SetColumn(ctrl, pending_rests[pair.Key].start);
                                Grid.SetRow(ctrl, text_row);
                                Grid.SetColumnSpan(ctrl, pending_rests[pair.Key].duration);
                                grid.Children.Add(ctrl);
                                
                                // reset memory
                                pending_rests[pair.Key] = (0, 0, 0);
                            }
                        }
                    }

                    barline_memory = measure.Barline;
                    current_position += measure.Denominator;
                }
                else if (bar is TimeSignature ts)
                {
                    for (int i = 2; i < nrows; i+= 2)
                    {
                        var stack = make_timesig(ts.Numerator, ts.Denominator);
                        Grid.SetColumn(stack, current_position);
                        Grid.SetRow(stack, i);
                        grid.Children.Add(stack);
                    }
                    current_position++;
                }

                // add barlines
                for (int i = 2; i < nrows; i += 2)
                {
                    Grid? bline = make_barline(barline_memory == null ? "|" : barline_memory.Text);

                    // when surrounded by two rests, the barline is omitted.
                    string staff_name = matrix.StaffNames[(i - 2) / 2];
                    if (barline_memory != null
                        && barline_memory.Text != "|")
                    {
                        bline = make_barline(barline_memory.Text);
                        if (pending_rests[staff_name].bars > 0)
                        {
                            var ctrl = make_barline_rest(pending_rests[staff_name].bars);
                            Grid.SetColumn(ctrl, pending_rests[staff_name].start);
                            Grid.SetRow(ctrl, i);
                            Grid.SetColumnSpan(ctrl, pending_rests[staff_name].duration);
                            grid.Children.Add(ctrl);
                                
                            // reset memory
                            pending_rests[staff_name] = (0, 0, 0);
                       }
                    }
                    else if ((pending_rests[staff_name].bars > 0)
                             && bar.Next is DisplayMeasure dm
                             && dm.Items[staff_name].Count == 0)
                    {
                        bline = null;
                        pending_rests[staff_name] = (
                            pending_rests[staff_name].start,
                            pending_rests[staff_name].duration + 1,
                            pending_rests[staff_name].bars
                        );
                    }
                    
                    if (bline != null)
                    {
                        Grid.SetColumn(bline!, current_position);
                        Grid.SetRow(bline!, i);
                        grid.Children.Add(bline!);
                    }
                }
            }
        }
    }
}