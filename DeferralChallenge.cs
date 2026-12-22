using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace BreakReminder
{
    internal enum ChallengeMode { Mixed, Digits, Quiz, Vocabulary, Poetry }

    internal static partial class DeferralChallenge
    {
        private static readonly Random Random = new Random();
        private static readonly ChallengeMode[] MixedModes =
        {
            ChallengeMode.Digits, ChallengeMode.Quiz, ChallengeMode.Vocabulary, ChallengeMode.Poetry
        };

        private static readonly Question[] QuizQuestions = new[]
        {
            new Question("octopus-heart-count", "章鱼有几颗心脏？", "三颗", "一颗", "两颗"),
            new Question("solar-system-largest-planet", "太阳系最大的行星是哪一颗？", "木星", "土星", "海王星"),
            new Question("powered-flight-mammal", "哪种哺乳动物能主动飞行？", "蝙蝠", "飞鼠", "蜜袋鼯"),
            new Question("primary-rainbow-outer-color", "彩虹的外缘通常是什么颜色？（主虹）", "红色", "紫色", "黄色"),
            new Question("mao-poem-orange-island", "毛泽东在哪首词里描绘了橘子洲一带的湘江秋景？",
                "《沁园春·长沙》", "《西江月·井冈山》", "《浪淘沙·北戴河》"),
            new Question("mao-loushanguan-tune", "毛泽东写娄山关战役时，用的是哪个词牌？", "忆秦娥", "清平乐", "念奴娇"),
            new Question("mao-plum-blossom-song-poet", "毛泽东写《卜算子·咏梅》时，借同题词回应了哪位宋代词人？", "陆游", "苏轼", "辛弃疾")
        }.Concat(CreateExtraQuizQuestions()).ToArray();

        private static readonly Question[] VocabularyQuestions =
        {
            new Question("vocab-vivid", "哪个词最接近 vivid 的意思？", "生动的", "安静的", "迟钝的"),
            new Question("vocab-concise", "哪个词最接近 concise 的意思？", "简明的", "犹豫的", "热闹的"),
            new Question("vocab-resilient", "哪个词最接近 resilient 的意思？", "能从挫折中恢复的", "容易分心的", "很有耐心的"),
            new Question("vocab-subtle", "哪个词最接近 subtle 的意思？", "微妙的", "猛烈的", "多余的")
        };

        private static readonly Poem[] Poems =
        {
            new Poem("《诗经·郑风·风雨》", "风雨如晦", "風雨如晦", "鸡鸣不已", "雞鳴不已",
                "风雨让白昼暗如夜，鸡啼仍一声接一声。"),
            new Poem("《诗经·秦风·蒹葭》第二章", "溯洄从之", "溯洄從之", "道阻且跻", "道阻且躋",
                "沿着河逆流去追寻那人，道路既难走又陡峭。"),
            new Poem("汉乐府·古辞《饮马长城窟行》", "客从远方来", "客從遠方來", "遗我双鲤鱼", "遺我雙鯉魚",
                "远方来客送来一对鲤鱼，诗中借它引出藏在其中的书信。"),
            new Poem("乐府古辞《十五从军征》", "兔从狗窦入", "兔從狗竇入", "雉从梁上飞", "雉從梁上飛",
                "兔子钻进狗洞，野鸡从梁上飞起。老兵还乡，只见家园荒废。"),
            new Poem("唐·王维《终南别业》", "行到水穷处", "行到水窮處", "坐看云起时", "坐看雲起時",
                "走到溪水尽头，便坐下来，闲看山间云气升起。"),
            new Poem("唐·杜甫《旅夜书怀》", "星垂平野阔", "星垂平野闊", "月涌大江流", "月湧大江流",
                "旷野无际，星辰仿佛垂到地平线；月影随江水翻涌。"),
            new Poem("宋·陆游《临安春雨初霁》", "小楼一夜听春雨", "小樓一夜聽春雨", "深巷明朝卖杏花", "深巷明朝賣杏花",
                "在小楼听了一夜春雨，料想清晨深巷里便会有人卖杏花。"),
            new Poem("宋·李清照《声声慢》", "梧桐更兼细雨", "梧桐更兼細雨", "到黄昏、点点滴滴", "到黃昏點點滴滴",
                "细雨打在梧桐叶上，直到黄昏还滴个不停。"),
            new Poem("宋·辛弃疾《菩萨蛮·书江西造口壁》", "青山遮不住", "青山遮不住", "毕竟东流去", "畢竟東流去",
                "重重青山挡不住江水，江水终究向东奔流。"),
            new Poem("元·白朴《天净沙·秋》", "孤村落日残霞", "孤村落日殘霞", "轻烟老树寒鸦", "輕煙老樹寒鴉",
                "夕阳余霞照着孤村，淡烟与老树寒鸦相映，点出清冷秋意。"),
            new Poem("元·张养浩《山坡羊·潼关怀古》", "峰峦如聚", "峰巒如聚", "波涛如怒", "波濤如怒",
                "群峰仿佛从四面聚拢，关下的黄河翻涌如怒。"),
            new Poem("明·于谦《石灰吟》", "千锤万凿出深山", "千錘萬鑿出深山", "烈火焚烧若等闲", "烈火焚燒若等閒",
                "石灰石经反复敲凿出山，又经历烈火烧炼。诗人借此写坚守操节。"),
            new Poem("明·杨慎《临江仙》", "滚滚长江东逝水", "滾滾長江東逝水", "浪花淘尽英雄", "浪花淘盡英雄",
                "长江奔流不息，昔日英雄也在岁月的推移中相继远去。"),
            new Poem("清·龚自珍《己亥杂诗》其五", "浩荡离愁白日斜", "浩蕩離愁白日斜", "吟鞭东指即天涯", "吟鞭東指即天涯",
                "夕阳中满怀离愁，扬鞭东去，身后京城已仿佛远隔天涯。"),
            new Poem("清·赵翼《论诗五首》其二", "江山代有才人出", "江山代有才人出", "各领风骚数百年", "各領風騷數百年",
                "每个时代都会出现才华出众的人，有各自引领文坛的作品。")
        };

        public static Round Pick(ChallengeMode mode, QuestionHistory history = null, DateTime? nowUtc = null)
        {
            if (mode != ChallengeMode.Mixed && !MixedModes.Contains(mode))
                throw new ArgumentOutOfRangeException("mode");

            DateTime now = nowUtc ?? DateTime.UtcNow;
            if (mode == ChallengeMode.Digits)
                return PickDigits(history, now);

            Question[] quizzes = QuizQuestions.Where(question => IsFresh(question.Key, history, now)).ToArray();
            Question[] words = VocabularyQuestions.Where(question => IsFresh(question.Key, history, now)).ToArray();
            Poem[] poems = Poems.Where(poem => IsFresh(poem.Key, history, now)).ToArray();
            var available = MixedModes.Where(kind =>
                (kind == ChallengeMode.Digits && mode == ChallengeMode.Mixed) ||
                (kind == ChallengeMode.Quiz && quizzes.Length > 0) ||
                (kind == ChallengeMode.Vocabulary && words.Length > 0) ||
                (kind == ChallengeMode.Poetry && poems.Length > 0)).ToArray();
            if (available.Length == 0)
                return PickDigits(history, now);
            if (!available.Contains(mode))
                mode = available[Random.Next(available.Length)];

            switch (mode)
            {
                case ChallengeMode.Digits:
                    return PickDigits(history, now);
                case ChallengeMode.Quiz:
                case ChallengeMode.Vocabulary:
                    var questions = mode == ChallengeMode.Quiz ? quizzes : words;
                    var question = questions[Random.Next(questions.Length)];
                    return new Round(mode, question.Key, question.Prompt, question.Answer,
                        options: question.Options.OrderBy(option => Random.Next()).ToArray());
                case ChallengeMode.Poetry:
                    var poem = poems[Random.Next(poems.Length)];
                    var recallFirstLine = Random.Next(2) == 0;
                    return new Round(mode, poem.Key, poem.Source,
                        recallFirstLine ? poem.FirstLine : poem.Answer,
                        alternateAnswer: recallFirstLine ? poem.TraditionalFirstLine : poem.TraditionalAnswer,
                        poem: poem, recallFirstLine: recallFirstLine);
                default:
                    throw new ArgumentOutOfRangeException("mode");
            }
        }

        private static Round PickDigits(QuestionHistory history, DateTime now)
        {
            const int sixDigitCount = 1000000;
            int first = Random.Next(sixDigitCount);
            for (int offset = 0; offset < sixDigitCount; offset++)
            {
                string digits = ((first + offset) % sixDigitCount).ToString("D6", CultureInfo.InvariantCulture);
                if (IsFresh("digits:" + digits, history, now))
                    return MakeDigits(digits);
            }

            // Keep a fresh challenge available even if every six-digit sequence was shown.
            for (long value = sixDigitCount; ; value++)
            {
                string digits = value.ToString(CultureInfo.InvariantCulture);
                if (IsFresh("digits:" + digits, history, now))
                    return MakeDigits(digits);
            }
        }

        private static Round MakeDigits(string digits)
        {
            return new Round(ChallengeMode.Digits, "digits:" + digits,
                string.Join("  ", digits.Select(digit => digit.ToString())), digits);
        }

        private static bool IsFresh(string key, QuestionHistory history, DateTime now)
        {
            return history == null || !history.HasSeen(key, now);
        }

        public static bool TryComplete(IWin32Window owner, ChallengeMode mode, Action<Form> register = null)
        {
            return TryComplete(owner, Pick(mode), register);
        }

        public static bool TryComplete(IWin32Window owner, Round round, Action<Form> register = null,
            bool practice = false, Func<bool> onEmergency = null, Action<bool> onFirstQuizAnswer = null,
            Func<bool> canShow = null, Action onShown = null)
        {
            if (round == null) throw new ArgumentNullException("round");
            using (var dialog = new ChallengeForm(round, practice, onEmergency, onFirstQuizAnswer, owner))
            {
                if (owner == null) dialog.StartPosition = FormStartPosition.CenterScreen;
                if (register != null) register(dialog);
                if (canShow != null && !canShow()) return false;
                if (onShown != null) dialog.Shown += delegate { if (dialog.Visible) onShown(); };
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        internal sealed class Round
        {
            public ChallengeMode Mode { get; private set; }
            public string Key { get; private set; }
            public string Preview { get; private set; }
            internal readonly string Answer;
            internal readonly string AlternateAnswer;
            internal readonly string[] Options;
            internal readonly Poem Poem;
            internal readonly bool RecallFirstLine;

            internal Round(ChallengeMode mode, string key, string preview, string answer, string[] options = null,
                string alternateAnswer = null, Poem poem = null, bool recallFirstLine = false)
            {
                Mode = mode;
                Key = key;
                Preview = preview;
                Answer = answer;
                Options = options;
                AlternateAnswer = alternateAnswer;
                Poem = poem;
                RecallFirstLine = recallFirstLine;
            }
        }

        private sealed class Question
        {
            public readonly string Key;
            public readonly string Prompt;
            public readonly string Answer;
            public readonly string[] Options;

            public Question(string id, string prompt, string answer, string other1, string other2)
            {
                Key = "question:" + id;
                Prompt = prompt;
                Answer = answer;
                Options = new[] { answer, other1, other2 };
            }
        }

        internal sealed class Poem
        {
            public readonly string Key;
            public readonly string Source;
            public readonly string FirstLine;
            public readonly string TraditionalFirstLine;
            public readonly string Answer;
            public readonly string TraditionalAnswer;
            public readonly string Explanation;

            public Poem(string source, string firstLine, string traditionalFirstLine, string answer, string traditionalAnswer,
                string explanation)
            {
                Key = "poem:" + firstLine + "|" + answer;
                Source = source;
                FirstLine = firstLine;
                TraditionalFirstLine = traditionalFirstLine;
                Answer = answer;
                TraditionalAnswer = traditionalAnswer;
                Explanation = explanation;
            }
        }

        private sealed class ChallengeForm : Form
        {
            private const int ReadingSeconds = 15;
            private const string EmergencyUnavailable = "今日紧急退出额度已用完";
            private readonly Font promptFont;
            private readonly Font digitsFont;
            private readonly Label prompt;
            private readonly Label detail;
            private readonly Label status;
            private readonly TextBox input;
            private readonly ComboBox options;
            private readonly Button submit;
            private readonly Button cancel;
            private readonly Panel body;
            private readonly TableLayoutPanel content;
            private readonly IWin32Window ownerWindow;
            private readonly Timer readTimer = new Timer { Interval = 100 };
            private readonly Stopwatch reading = new Stopwatch();
            private readonly string answer;
            private readonly string alternateAnswer;
            private readonly Poem poem;
            private readonly bool recallFirstLine;
            private readonly bool practice;
            private readonly Func<bool> onEmergency;
            private readonly bool choiceAnswer;
            private readonly Action<bool> onFirstQuizAnswer;
            private bool firstQuizAnswerReported;
            private bool reviewingPoem;
            private bool emergencyUnavailable;

            public ChallengeForm(Round round, bool practice, Func<bool> onEmergency, Action<bool> onFirstQuizAnswer,
                IWin32Window ownerWindow)
            {
                var mode = round.Mode;
                answer = round.Answer;
                alternateAnswer = round.AlternateAnswer;
                poem = round.Poem;
                recallFirstLine = round.RecallFirstLine;
                this.practice = practice;
                this.onEmergency = onEmergency;
                this.ownerWindow = ownerWindow;
                choiceAnswer = mode == ChallengeMode.Quiz || mode == ChallengeMode.Vocabulary;
                this.onFirstQuizAnswer = mode == ChallengeMode.Quiz ? onFirstQuizAnswer : null;

                SuspendLayout();
                Text = practice ? "休息挑战" : "延期挑战";
                AutoScaleDimensions = new SizeF(96, 96);
                AutoScaleMode = AutoScaleMode.Dpi;
                ClientSize = new Size(410, 296);
                MinimumSize = new Size(265, 190);
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.Sizable;
                ShowInTaskbar = false;
                MaximizeBox = false;
                MinimizeBox = false;

                body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0 };
                content = new TableLayoutPanel
                {
                    Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Padding = new Padding(16, 16, 16, 10), ColumnCount = 1, RowCount = 5
                };
                content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                for (int row = 0; row < content.RowCount; row++)
                    content.RowStyles.Add(new RowStyle(SizeType.AutoSize));

                prompt = MakeLabel(new Padding(0, 0, 0, 12));
                detail = MakeLabel(new Padding(0, 0, 0, 10));
                status = MakeLabel(new Padding(0, 2, 0, 0));
                input = new TextBox
                {
                    MaxLength = 48, TabIndex = 0, AccessibleName = "作答",
                    Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 0, 8)
                };
                options = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    TabIndex = 0,
                    AccessibleName = "选择答案",
                    Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 0, 8)
                };
                content.Controls.Add(prompt, 0, 0);
                content.Controls.Add(detail, 0, 1);
                content.Controls.Add(input, 0, 2);
                content.Controls.Add(options, 0, 3);
                content.Controls.Add(status, 0, 4);
                body.Controls.Add(content);

                var footer = new FlowLayoutPanel
                {
                    FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom,
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Padding = new Padding(8, 3, 8, 10), TabIndex = 1
                };
                submit = new Button
                {
                    Text = practice ? "完成" : "确认", TabIndex = 0, AutoSize = true,
                    MinimumSize = new Size(84, 32), Margin = new Padding(2, 3, 2, 3)
                };
                submit.Click += Submit;
                cancel = new Button
                {
                    Text = "取消", DialogResult = DialogResult.Cancel, TabIndex = 1, AutoSize = true,
                    MinimumSize = new Size(76, 32), Margin = new Padding(2, 3, 2, 3)
                };
                footer.Controls.Add(cancel);
                footer.Controls.Add(submit);
                AcceptButton = submit;
                CancelButton = cancel;
                Controls.Add(body);
                Controls.Add(footer);

                input.Visible = mode == ChallengeMode.Digits;
                options.Visible = choiceAnswer;
                detail.Visible = !choiceAnswer;
                switch (mode)
                {
                    case ChallengeMode.Digits:
                        prompt.Text = "请输入下方的 " + answer.Length + " 位数字。";
                        detail.Text = round.Preview;
                        ActiveControl = input;
                        break;
                    case ChallengeMode.Quiz:
                    case ChallengeMode.Vocabulary:
                        prompt.Text = round.Preview;
                        options.Items.AddRange(round.Options);
                        ActiveControl = options;
                        break;
                    case ChallengeMode.Poetry:
                        prompt.Text = "先读这两句。15 秒后，会请你补写其中一句。";
                        ShowPoem();
                        status.Text = "阅读时间还有 15 秒";
                        submit.Enabled = false;
                        readTimer.Tick += UpdateReading;
                        Shown += StartReading;
                        ActiveControl = cancel;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException("mode");
                }
                ReminderTheme.Apply(this, submit);
                promptFont = new Font(Font.FontFamily, 12f, FontStyle.Bold);
                prompt.Font = promptFont;
                if (!SystemInformation.HighContrast)
                {
                    status.ForeColor = ReminderTheme.Muted;
                    if (mode == ChallengeMode.Digits || mode == ChallengeMode.Poetry)
                        detail.BackColor = ReminderTheme.Surface;
                }
                if (mode == ChallengeMode.Digits)
                {
                    digitsFont = new Font("Consolas", 27f, FontStyle.Bold);
                    detail.Font = digitsFont;
                    detail.TextAlign = ContentAlignment.MiddleCenter;
                }
                else if (mode == ChallengeMode.Poetry)
                {
                    detail.Padding = new Padding(10, 7, 10, 7);
                }
                content.SizeChanged += delegate { WrapBodyText(); };
                ResumeLayout(true);
                WrapBodyText();
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                Screen screen = ownerWindow == null ? Screen.FromControl(this) : Screen.FromHandle(ownerWindow.Handle);
                FitToWorkingArea(screen.WorkingArea);
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                body.ScrollControlIntoView(prompt);
            }

            private void FitToWorkingArea(Rectangle workArea)
            {
                MinimumSize = new Size(Math.Min(MinimumSize.Width, workArea.Width),
                    Math.Min(MinimumSize.Height, workArea.Height));
                int width = Math.Min(Width, workArea.Width);
                int height = Math.Min(Height, workArea.Height);
                Bounds = new Rectangle(Math.Max(workArea.Left, Math.Min(Left, workArea.Right - width)),
                    Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - height)), width, height);
            }

            private void WrapBodyText()
            {
                int width = Math.Max(1, content.ClientSize.Width - content.Padding.Horizontal);
                var maximum = new Size(width, 0);
                if (prompt.MaximumSize == maximum && detail.MaximumSize == maximum && status.MaximumSize == maximum)
                    return;
                content.SuspendLayout();
                prompt.MaximumSize = maximum;
                detail.MaximumSize = maximum;
                status.MaximumSize = maximum;
                content.ResumeLayout(true);
            }

            private static Label MakeLabel(Padding margin)
            {
                return new Label
                {
                    AutoSize = true, UseMnemonic = false, Margin = margin,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right
                };
            }

            private void StartReading(object sender, EventArgs e)
            {
                reading.Start();
                readTimer.Start();
            }

            private void UpdateReading(object sender, EventArgs e)
            {
                var secondsLeft = (int)Math.Ceiling(ReadingSeconds - reading.Elapsed.TotalSeconds);
                if (secondsLeft > 0)
                {
                    string remaining = string.Format("阅读时间还有 {0} 秒", secondsLeft);
                    status.Text = emergencyUnavailable ? remaining + " · " + EmergencyUnavailable : remaining;
                    return;
                }

                readTimer.Stop();
                reading.Stop();
                prompt.Text = recallFirstLine ? "请补写上句。" : "请补写下句。";
                detail.Text = (recallFirstLine ? "＿＿＿＿＿，\r\n" + poem.Answer :
                    poem.FirstLine + "，\r\n＿＿＿＿＿") + "\r\n" + poem.Source;
                status.Text = emergencyUnavailable ? EmergencyUnavailable : "";
                input.Visible = true;
                submit.Enabled = true;
                input.Focus();
            }

            private void ShowPoem()
            {
                detail.Text = poem.FirstLine + "，" + poem.Answer + "。\r\n" +
                    poem.Source + "\r\n\r\n" + poem.Explanation;
            }

            private void Submit(object sender, EventArgs e)
            {
                if (reviewingPoem)
                {
                    DialogResult = DialogResult.OK;
                    return;
                }

                string entered = choiceAnswer ? options.Text : NormalizeAnswer(input.Text);
                string expected = poem == null ? answer : NormalizeAnswer(answer);
                bool correct = entered == expected || (poem != null && entered == NormalizeAnswer(alternateAnswer));
                if (onFirstQuizAnswer != null && !firstQuizAnswerReported && !string.IsNullOrWhiteSpace(entered))
                {
                    firstQuizAnswerReported = true;
                    onFirstQuizAnswer(correct);
                }
                if (!correct)
                {
                    status.Text = choiceAnswer && options.SelectedIndex < 0
                        ? "请选择一个答案。"
                        : "答案不正确，请再试一次。";
                    if (input.Visible)
                    {
                        input.Focus();
                        input.SelectAll();
                    }
                    body.ScrollControlIntoView(status);
                    return;
                }

                if (poem == null)
                {
                    DialogResult = DialogResult.OK;
                    return;
                }

                reviewingPoem = true;
                prompt.Text = "答对了";
                ShowPoem();
                status.Text = "";
                input.Visible = false;
                if (!practice) submit.Text = "继续延期";
                submit.Focus();
                body.ScrollControlIntoView(prompt);
            }

            protected override bool ProcessCmdKey(ref Message message, Keys keyData)
            {
                if (keyData == Keys.Escape && onEmergency != null)
                {
                    if (!onEmergency())
                    {
                        emergencyUnavailable = true;
                        status.Text = EmergencyUnavailable;
                        body.ScrollControlIntoView(status);
                    }
                    return true;
                }
                return base.ProcessCmdKey(ref message, keyData);
            }

            private static string NormalizeAnswer(string value)
            {
                // A partially composed or malformed input can be corrected and resubmitted.
                try { value = value.Normalize(NormalizationForm.FormKC); }
                catch (ArgumentException) { return ""; }
                return new string(value.Where(character =>
                    !char.IsWhiteSpace(character) && !char.IsPunctuation(character)).ToArray());
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    readTimer.Dispose();
                    if (promptFont != null) promptFont.Dispose();
                    if (digitsFont != null) digitsFont.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
