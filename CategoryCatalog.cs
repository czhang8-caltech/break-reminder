using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace BreakReminder
{
    internal sealed class CategoryCatalog
    {
        private static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;
        internal static readonly string[] DefaultChoices = { "科研学习", "写作", "会议", "游戏", "其他" };
        private readonly string path;
        private List<Category> categories;

        public CategoryCatalog(string path = null)
        {
            this.path = Path.GetFullPath(path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BreakReminder", "categories.xml"));
        }

        public string[] Choices
        {
            get { return Entries.Where(entry => !entry.Archived).Select(entry => entry.Name).ToArray(); }
        }

        internal Category[] Entries
        {
            get
            {
                EnsureLoaded();
                return categories.OrderBy(entry => entry.Archived).ThenBy(entry => entry.Name, StringComparer.CurrentCulture).ToArray();
            }
        }

        public string Resolve(string category)
        {
            string name = Clean(category);
            if (name.Length == 0)
                return name;
            EnsureLoaded();
            Category match = Find(categories, name);
            return match == null ? name : match.Name;
        }

        public void Import(IEnumerable<string> previousLabels)
        {
            EnsureLoaded();
            var updated = new List<Category>(categories);
            foreach (string label in previousLabels.Select(Clean).Where(name => name.Length != 0).Distinct(NameComparer))
                if (Find(updated, label) == null)
                    updated.Add(new Category(label, false, new string[0]));
            if (updated.Count != categories.Count)
                Save(updated);
        }

        public void Remember(string category)
        {
            Import(new[] { category });
        }

        internal void Rename(string oldName, string newName)
        {
            newName = Clean(newName);
            if (newName.Length == 0)
                throw new ArgumentException("请输入分类名称。");
            try { XmlConvert.VerifyXmlChars(newName); }
            catch (XmlException) { throw new ArgumentException("分类名称包含无效字符。"); }
            EnsureLoaded();
            Category entry = Find(categories, oldName);
            Category owner = Find(categories, newName);
            if (entry == null)
                throw new ArgumentException("找不到要修改的分类。");
            if (owner != null && owner != entry)
                throw new ArgumentException("这个名称已被一个分类或它的旧名称使用。");
            if (entry.Name == newName)
                return;
            string[] aliases = entry.Aliases.Concat(new[] { entry.Name })
                .Where(alias => !NameComparer.Equals(alias, newName)).ToArray();
            Replace(entry, new Category(newName, entry.Archived, aliases));
        }

        internal void SetArchived(string name, bool archived)
        {
            EnsureLoaded();
            Category entry = Find(categories, name);
            if (entry != null && entry.Archived != archived)
                Replace(entry, new Category(entry.Name, archived, entry.Aliases));
        }

        private void Replace(Category entry, Category replacement)
        {
            Save(categories.Select(item => item == entry ? replacement : item).ToList());
        }

        private void EnsureLoaded()
        {
            if (categories != null)
                return;
            try
            {
                using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                {
                    XElement root = XDocument.Load(reader).Root;
                    if (root == null || root.Name != "categories" || (string)root.Attribute("version") != "1" ||
                        root.Elements().Any(element => element.Name != "category"))
                        throw new InvalidDataException("Invalid category catalog.");
                    var names = new HashSet<string>(NameComparer);
                    var loaded = new List<Category>();
                    foreach (XElement item in root.Elements())
                    {
                        string name = Clean((string)item.Attribute("name"));
                        bool archived = (bool)item.Attribute("archived");
                        string[] aliases = item.Elements("alias").Select(alias => Clean(alias.Value)).ToArray();
                        if (item.Elements().Count() != aliases.Length ||
                            aliases.Concat(new[] { name }).Any(value => value.Length == 0 || !names.Add(value)))
                            throw new InvalidDataException("Invalid or duplicate category name.");
                        loaded.Add(new Category(name, archived, aliases));
                    }
                    categories = loaded;
                }
            }
            catch (FileNotFoundException) { LoadDefaults(); }
            catch (DirectoryNotFoundException) { LoadDefaults(); }
            catch (XmlException error) { throw new InvalidDataException("Invalid category catalog.", error); }
            catch (ArgumentException error) { throw new InvalidDataException("Invalid category catalog.", error); }
            catch (FormatException error) { throw new InvalidDataException("Invalid category catalog.", error); }
        }

        private void LoadDefaults()
        {
            categories = DefaultChoices.Select(name => new Category(name, false, new string[0])).ToList();
        }

        private void Save(List<Category> updated)
        {
            var root = new XElement("categories", new XAttribute("version", 1), updated.Select(entry =>
                new XElement("category", new XAttribute("name", entry.Name), new XAttribute("archived", entry.Archived),
                    entry.Aliases.Select(alias => new XElement("alias", alias)))));
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, "categories-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, NewLineHandling = NewLineHandling.Entitize }))
                        root.Save(writer);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
                categories = updated;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static Category Find(IEnumerable<Category> entries, string name)
        {
            return entries.FirstOrDefault(entry => NameComparer.Equals(entry.Name, name) || entry.Aliases.Contains(name, NameComparer));
        }

        private static string Clean(string category)
        {
            return (category ?? "").Trim();
        }

        internal sealed class Category
        {
            public readonly string Name;
            public readonly bool Archived;
            public readonly string[] Aliases;

            public Category(string name, bool archived, string[] aliases)
            {
                Name = name;
                Archived = archived;
                Aliases = aliases;
            }

            public override string ToString() { return Archived ? Name + "（已归档）" : Name; }
        }
    }

    internal sealed class CategoryManagerForm : Form
    {
        private readonly CategoryCatalog catalog;
        private readonly ListBox choices;
        private readonly TextBox name;
        private readonly Button rename;
        private readonly Button archive;
        private readonly Label status;

        public CategoryManagerForm(CategoryCatalog catalog)
        {
            this.catalog = catalog;
            Text = "起身休息 · 管理分类";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(430, 340);
            MinimumSize = new Size(340, 260);
            MinimizeBox = false;
            ShowInTaskbar = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5,
                Padding = new Padding(14), AutoScroll = true };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int row = 2; row < layout.RowCount; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { AutoSize = true, Text = "改名会更新回顾中的标签。归档只会从下拉列表隐藏。" }, 0, 0);
            choices = new ListBox { AccessibleName = "已有分类", IntegralHeight = false, HorizontalScrollbar = true,
                Dock = DockStyle.Fill, MinimumSize = new Size(0, 50), Margin = new Padding(3, 8, 3, 6) };
            layout.Controls.Add(choices, 0, 1);
            name = new TextBox { AccessibleName = "分类名称", Dock = DockStyle.Top };
            layout.Controls.Add(name, 0, 2);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            rename = new Button { AutoSize = true, Text = "保存名称" };
            archive = new Button { AutoSize = true, Text = "归档" };
            var close = new Button { AutoSize = true, Text = "关闭", DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { rename, archive, close });
            layout.Controls.Add(buttons, 0, 3);
            status = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
            layout.Controls.Add(status, 0, 4);
            Controls.Add(layout);
            CancelButton = close;
            ReminderTheme.Apply(this, rename);
            if (!SystemInformation.HighContrast)
            {
                choices.BackColor = ReminderTheme.Surface;
                choices.ForeColor = ReminderTheme.Ink;
            }

            choices.SelectedIndexChanged += delegate { SyncSelection(); };
            rename.Click += delegate
            {
                var entry = choices.SelectedItem as CategoryCatalog.Category;
                if (entry != null)
                    UpdateCatalog(delegate { catalog.Rename(entry.Name, name.Text); }, name.Text, "名称已保存。");
            };
            archive.Click += delegate
            {
                var entry = choices.SelectedItem as CategoryCatalog.Category;
                if (entry != null)
                    UpdateCatalog(delegate { catalog.SetArchived(entry.Name, !entry.Archived); }, entry.Name,
                        entry.Archived ? "分类已恢复。" : "分类已归档。");
            };
            UpdateCatalog(delegate { }, null, "选择一个分类即可改名、归档或恢复。");
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            DiaryWindow.FitToWorkingArea(this, Screen.FromControl(Owner ?? this).WorkingArea);
        }

        private void UpdateCatalog(Action update, string selection, string message)
        {
            try
            {
                update();
                CategoryCatalog.Category[] available = catalog.Entries;
                choices.Items.Clear();
                choices.Items.AddRange(available);
                int index = Array.FindIndex(available, entry => string.Equals(entry.Name, (selection ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                choices.SelectedIndex = index >= 0 ? index : available.Length > 0 ? 0 : -1;
                status.Text = message;
            }
            catch (ArgumentException error) { status.Text = error.Message; }
            catch (InvalidDataException) { status.Text = "无法读取分类文件，原文件已保留。"; }
            catch (IOException) { status.Text = "无法读取或保存分类，请检查本机的分类文件。"; }
            catch (UnauthorizedAccessException) { status.Text = "无法访问本机的分类文件。"; }
            catch (System.Security.SecurityException) { status.Text = "无法访问本机的分类文件。"; }
            SyncSelection(choices.SelectedIndex < 0);
        }

        private void SyncSelection(bool updateText = true)
        {
            var entry = choices.SelectedItem as CategoryCatalog.Category;
            rename.Enabled = archive.Enabled = name.Enabled = entry != null;
            archive.Text = entry != null && entry.Archived ? "恢复" : "归档";
            if (updateText)
                name.Text = entry == null ? "" : entry.Name;
        }
    }
}
