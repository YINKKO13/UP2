using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Practice;

/// <summary>Единое окно входа, каталога и заказов; права проверяются перед изменением данных.</summary>
internal sealed class StoreWindow : Window
{
    private string role = "Гость";
    private string fullName = "Гость";
    private ListBox? productList;
    private TextBox? search;
    private ComboBox? filter;
    private ComboBox? sort;
    private DataTable? products;
    private DataRow? SelectedProduct => (productList?.SelectedItem as ListBoxItem)?.Tag as DataRow;
    private bool IsAdmin => role == "Администратор";
    private bool CanManage => IsAdmin || role == "Менеджер";
    private static string ImageDirectory => Path.Combine(AppContext.BaseDirectory, "images");

    public StoreWindow()
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Width = 1180;
        Height = 800;
        MinWidth = 850;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = LoadImage("icon.png");
        ShowLogin();
    }

    private static Brush BrushFor(string key) => (Brush)Application.Current.FindResource(key);
    private static string Text(DataRow row, string column) => Convert.ToString(row[column], CultureInfo.CurrentCulture) ?? "";
    private static int Int(DataRow row, string column) => Convert.ToInt32(row[column]);
    private static decimal Money(DataRow row, string column) => Convert.ToDecimal(row[column]);
    private static string Currency(decimal value) => value.ToString("N2") + " ₽";

    /// <summary>Читает изображение без удержания файлового дескриптора, подставляя заглушку при ошибке.</summary>
    private static BitmapImage? LoadImage(string? file)
    {
        foreach (var name in new[] { file, "picture.png" })
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            try
            {
                var image = new BitmapImage();
                using var stream = File.OpenRead(Path.Combine(ImageDirectory, Path.GetFileName(name)));
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }
        return null;
    }

    private static TextBlock Label(string value, double size = 15, bool bold = false) => new()
    {
        Text = value, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4)
    };

    private static Button Button(string title, Action action)
    {
        var button = new Button { Content = title };
        button.Click += (_, _) => Guard(action);
        return button;
    }

    /// <summary>Отображает исключения в понятном диалоге и выводит подробности в отладчик.</summary>
    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            MessageBox.Show(ex.Message, "Ошибка — проверьте данные и повторите действие", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void Info(string text) => MessageBox.Show(text, "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
    private static bool Confirm(string text) => MessageBox.Show(text, "Подтверждение удаления", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    private void RequireAdmin()
    {
        if (!IsAdmin) throw new InvalidOperationException("Действие доступно только администратору.");
    }

    private DockPanel Page(string title)
    {
        Title = Variant.Company + " — " + title;
        var panel = new DockPanel { LastChildFill = true };
        var header = new DockPanel { Background = BrushFor("Secondary"), Margin = new Thickness(0,0,0,10) };
        var logo = new Image { Source = LoadImage("icon.png"), Width = 80, Height = 60, Stretch = Stretch.Uniform, Margin = new Thickness(10) };
        DockPanel.SetDock(logo, Dock.Left);
        header.Children.Add(logo);
        var identity = Label(fullName, 15, true);
        identity.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(identity, Dock.Right);
        header.Children.Add(identity);
        var heading = Label(Variant.Company + "\n" + title, 19, true);
        heading.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(heading);
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        Content = panel;
        return panel;
    }

    private void ShowLogin()
    {
        role = "Гость";
        fullName = "Гость";
        var page = Page("Авторизация");
        var form = new StackPanel { Width = 360, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var login = new TextBox();
        var password = new PasswordBox();
        form.Children.Add(Label("Вход в систему", 25, true));
        form.Children.Add(Label("Логин"));
        form.Children.Add(login);
        form.Children.Add(Label("Пароль"));
        form.Children.Add(password);
        var enter = Button("Войти", () =>
        {
            if (string.IsNullOrWhiteSpace(login.Text) || password.Password.Length == 0)
                throw new ArgumentException("Введите логин и пароль.");
            var user = Database.Authenticate(login.Text, password.Password);
            if (user == null) throw new ArgumentException("Неверный логин или пароль. Проверьте учётные данные.");
            role = Text(user, "role");
            fullName = Text(user, "full_name");
            try { ShowProducts(); }
            catch { ShowLogin(); throw; }
        });
        enter.IsDefault = true;
        form.Children.Add(enter);
        form.Children.Add(Button("Войти как гость", () => { role = "Гость"; fullName = "Гость"; ShowProducts(); }));
        page.Children.Add(form);
    }

    private void ShowProducts()
    {
        products = Database.Query("SELECT * FROM v_products ORDER BY id");
        var page = Page("Каталог товаров");
        var tools = new WrapPanel { Margin = new Thickness(10,0,10,5) };
        tools.Children.Add(Button("Выход", ShowLogin));
        search = new TextBox { Width = 240, ToolTip = "Поиск по текстовым полям" };
        filter = new ComboBox();
        sort = new ComboBox();
        if (CanManage)
        {
            tools.Children.Add(Label("Поиск"));
            tools.Children.Add(search);
            string column = Variant.FilterKind;
            if (column == "discount")
            {
                foreach (string value in new[] { "Все диапазоны", "0–11,99%", "12–18,99%", "19% и более" }) filter.Items.Add(value);
            }
            else
            {
                filter.Items.Add(column == "supplier" ? "Все поставщики" : "Все производители");
                foreach (string value in products.AsEnumerable().Select(r => Text(r,column)).Distinct().OrderBy(x => x)) filter.Items.Add(value);
            }
            filter.SelectedIndex = 0;
            tools.Children.Add(filter);
            foreach (string value in new[] { "Без сортировки", "Остаток ↑", "Остаток ↓", "Цена ↑", "Цена ↓" }) sort.Items.Add(value);
            if (Variant.DiscountSort)
            {
                sort.Items.Add("Скидка ↑");
                sort.Items.Add("Скидка ↓");
            }
            sort.SelectedIndex = 0;
            tools.Children.Add(sort);
            tools.Children.Add(Button("Заказы", ShowOrders));
        }
        if (IsAdmin)
        {
            tools.Children.Add(Button("Добавить товар", () => EditProduct(null)));
            tools.Children.Add(Button("Изменить товар", () => EditProduct(SelectedProduct ?? throw new ArgumentException("Выберите товар."))));
            tools.Children.Add(Button("Удалить товар", DeleteProduct));
        }
        DockPanel.SetDock(tools, Dock.Top);
        page.Children.Add(tools);
        productList = new ListBox { Margin = new Thickness(12), HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.White };
        page.Children.Add(productList);
        productList.MouseDoubleClick += (_, e) =>
        {
            if (IsAdmin && SelectedProduct != null && e.ChangedButton == MouseButton.Left) Guard(() => EditProduct(SelectedProduct));
        };
        if (IsAdmin) productList.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && SelectedProduct != null) Guard(() => EditProduct(SelectedProduct)); };
        search.TextChanged += (_, _) => Guard(RenderProducts);
        filter.SelectionChanged += (_, _) => Guard(RenderProducts);
        sort.SelectionChanged += (_, _) => Guard(RenderProducts);
        RenderProducts();
    }

    /// <summary>Совместно применяет текстовый поиск, фильтр и сортировку без отдельной кнопки.</summary>
    private void RenderProducts()
    {
        if (products == null || productList == null || search == null || filter == null || sort == null) return;
        IEnumerable<DataRow> query = products.AsEnumerable();
        if (CanManage)
        {
            var words = search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(word => word.Trim()).Where(word => word.Length > 0).ToArray();
            query = query.Where(r => words.All(word => new[] { "article", "name", "description", "category", "supplier", "manufacturer", "unit", "photo" }.Any(c => Text(r,c).IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0)));
            if (filter.SelectedIndex > 0)
            {
                int index = filter.SelectedIndex;
                if (Variant.FilterKind == "discount") query = query.Where(r => index == 1 ? Money(r,"discount") < 12 : index == 2 ? Money(r,"discount") >= 12 && Money(r,"discount") < 19 : Money(r,"discount") >= 19);
                else query = query.Where(r => Text(r,Variant.FilterKind) == (string)filter.SelectedItem);
            }
            string column = sort.SelectedIndex switch { 1 or 2 => "stock", 3 or 4 => "price", 5 or 6 => "discount", _ => "id" };
            query = sort.SelectedIndex is 2 or 4 or 6 ? query.OrderByDescending(r => Money(r,column)) : query.OrderBy(r => Money(r,column));
        }
        productList.Items.Clear();
        foreach (var row in query) productList.Items.Add(ProductCard(row));
    }

    private ListBoxItem ProductCard(DataRow row)
    {
        decimal discount = Money(row,"discount");
        bool outOfStock = Int(row,"stock") == 0;
        bool dark = !outOfStock && discount > Variant.DiscountThreshold && Variant.DarkDiscount;
        var card = new Grid { Background = outOfStock ? BrushFor("OutOfStock") : discount > Variant.DiscountThreshold ? BrushFor("Discount") : Brushes.White, Margin = new Thickness(2), MinHeight = 145 };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        card.ColumnDefinitions.Add(new ColumnDefinition());
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(115) });
        var photo = new Image { Source = LoadImage(Text(row,"photo")), Stretch = Stretch.Uniform, Margin = new Thickness(8), Height = 125 };
        card.Children.Add(photo);
        var details = new StackPanel { Margin = new Thickness(8) };
        Grid.SetColumn(details, 1);
        card.Children.Add(details);
        void Add(string t, bool bold = false)
        {
            var label = Label(t, 15, bold);
            if (dark) label.Foreground = Brushes.White;
            details.Children.Add(label);
        }
        Add(Text(row,"category") + " | " + Text(row,"name"), true);
        Add("Артикул: " + Text(row,"article") + " • " + Text(row,"description"));
        Add("Производитель: " + Text(row,"manufacturer") + " | Поставщик: " + Text(row,"supplier"));
        var prices = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        if (discount > 0)
        {
            var oldPrice = Label(Currency(Money(row,"price")));
            oldPrice.Foreground = Brushes.Red;
            oldPrice.TextDecorations = TextDecorations.Strikethrough;
            prices.Children.Add(oldPrice);
        }
        prices.Children.Add(Label(Currency(Money(row,"price")*(100-discount)/100), 16, true));
        details.Children.Add(prices);
        Add("Единица: " + Text(row,"unit") + " | На складе: " + Text(row,"stock"));
        var badge = Label("Скидка\n" + discount.ToString("0.##") + "%", 18, true);
        badge.TextAlignment = TextAlignment.Center;
        badge.VerticalAlignment = VerticalAlignment.Center;
        if (dark) badge.Foreground = Brushes.White;
        Grid.SetColumn(badge,2);
        card.Children.Add(badge);
        return new ListBoxItem { Content = card, Tag = row, Padding = new Thickness(2) };
    }

    private static ComboBox Lookup(string table, string display, int? id)
    {
        string sql = table switch
        {
            "categories" or "suppliers" or "manufacturers" or "units" or "order_statuses" => $"SELECT id,name FROM {table} ORDER BY name",
            "pickup_points" => "SELECT id,address FROM pickup_points ORDER BY id",
            "users" => "SELECT id,full_name + N' (' + login + N')' AS full_name FROM users ORDER BY full_name",
            _ => throw new ArgumentException("Неизвестный справочник.")
        };
        var combo = new ComboBox { ItemsSource = Database.Query(sql).DefaultView, DisplayMemberPath = display, SelectedValuePath = "id" };
        if (id.HasValue) combo.SelectedValue = id.Value;
        else combo.SelectedIndex = 0;
        return combo;
    }

    private (Window Dialog, StackPanel Fields) Editor(string title)
    {
        var fields = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window { Title = title, Owner = this, Width = 680, Height = 760, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Icon = Icon };
        fields.Children.Add(Label(title, 23, true));
        return (dialog,fields);
    }

    private static T Field<T>(StackPanel fields, string label, T input) where T : Control
    {
        fields.Children.Add(Label(label));
        fields.Children.Add(input);
        return input;
    }

    private static string Required(TextBox box, string name)
    {
        if (string.IsNullOrWhiteSpace(box.Text)) throw new ArgumentException("Заполните поле «" + name + "».");
        return box.Text.Trim();
    }

    private static decimal ParseDecimal(TextBox box, string name, decimal max)
    {
        if (!decimal.TryParse(box.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) || value < 0 || value > max || decimal.Round(value,2) != value)
            throw new ArgumentException("Поле «"+name+"»: введите неотрицательное число до "+max+" (не более двух знаков после запятой).");
        return value;
    }

    private static int ParseInt(TextBox box, string name)
    {
        if (!int.TryParse(box.Text, out int value) || value < 0) throw new ArgumentException("Поле «"+name+"»: введите неотрицательное целое число.");
        return value;
    }

    private static int SelectedId(ComboBox box) => box.SelectedValue is int id ? id : throw new ArgumentException("Выберите значение из списка.");

    /// <summary>Открывает единственный модальный редактор товара и сохраняет изменения атомарно.</summary>
    private void EditProduct(DataRow? row)
    {
        RequireAdmin();
        var (dialog,fields) = Editor(row == null ? "Добавление товара" : "Редактирование товара");
        string Get(string c) => row == null ? "" : Text(row,c);
        int? GetId(string c) => row == null ? null : Int(row,c);
        if (row != null) Field(fields,"ID",new TextBox { Text = Get("id"), IsReadOnly = true });
        var article = Field(fields,"Артикул",new TextBox { Text = Get("article"), MaxLength = 40 });
        var name = Field(fields,"Наименование",new TextBox { Text = Get("name"), MaxLength = 500 });
        var category = Field(fields,"Категория",Lookup("categories","name",GetId("category_id")));
        var description = Field(fields,"Описание",new TextBox { Text = Get("description"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80 });
        var manufacturer = Field(fields,"Производитель",Lookup("manufacturers","name",GetId("manufacturer_id")));
        var supplier = Field(fields,"Поставщик",Lookup("suppliers","name",GetId("supplier_id")));
        var price = Field(fields,"Цена",new TextBox { Text = row == null ? "0" : Get("price") });
        var unit = Field(fields,"Единица измерения",Lookup("units","name",GetId("unit_id")));
        var stock = Field(fields,"Количество на складе",new TextBox { Text = row == null ? "0" : Get("stock") });
        var discount = Field(fields,"Действующая скидка, %",new TextBox { Text = row == null ? "0" : Get("discount") });
        var preview = new Image { Source = LoadImage(Get("photo")), Height = 130, Stretch = Stretch.Uniform };
        fields.Children.Add(preview);
        string? pendingPhoto = null;
        fields.Children.Add(Button("Выбрать / заменить фото", () =>
        {
            var picker = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp" };
            if (picker.ShowDialog(dialog) != true) return;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(picker.FileName);
            bitmap.EndInit();
            preview.Source = bitmap;
            pendingPhoto = picker.FileName;
        }));
        fields.Children.Add(Button("Сохранить", () =>
        {
            RequireAdmin();
            var values = new object?[] { Required(article,"Артикул"),Required(name,"Наименование"),SelectedId(unit),ParseDecimal(price,"Цена",9999999999.99m),SelectedId(supplier),SelectedId(manufacturer),SelectedId(category),ParseDecimal(discount,"Скидка",100),ParseInt(stock,"Количество"),description.Text.Trim() };
            string? oldPhoto = row == null || string.IsNullOrEmpty(Get("photo")) ? null : Get("photo");
            string? photo = oldPhoto;
            bool created = false;
            try
            {
                if (pendingPhoto != null)
                {
                    photo = SavePhoto(pendingPhoto);
                    created = true;
                }
                using var connection = Database.Open();
                using var tx = Database.BeginTransaction(connection, IsolationLevel.Serializable);
                int id = row == null ? Database.NextId(connection,tx,"products") : Int(row,"id");
                var args = values.Concat(new object?[] { photo,id }).ToArray();
                string sql = row == null ? "INSERT INTO products(article,name,unit_id,price,supplier_id,manufacturer_id,category_id,discount,stock,description,photo,id) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11)" : "UPDATE products SET article=@p0,name=@p1,unit_id=@p2,price=@p3,supplier_id=@p4,manufacturer_id=@p5,category_id=@p6,discount=@p7,stock=@p8,description=@p9,photo=@p10 WHERE id=@p11";
                if (Database.Execute(connection,tx,sql,args) != 1) throw new InvalidOperationException("Товар не найден. Обновите список.");
                tx.Commit();
            }
            catch
            {
                if (created && photo != null) TryDeleteFile(photo);
                throw;
            }
            if (created && oldPhoto != null) DeleteUnusedPhoto(oldPhoto);
            dialog.DialogResult = true;
        }));
        fields.Children.Add(Button("Назад / отмена", () => dialog.DialogResult = false));
        if (dialog.ShowDialog() == true)
        {
            RefreshProducts();
            Info("Товар сохранён.");
        }
    }

    /// <summary>Пропорционально уменьшает изображение до 300×200 пикселей и сохраняет уникальный PNG.</summary>
    private static string SavePhoto(string source)
    {
        Directory.CreateDirectory(ImageDirectory);
        var decoder = BitmapDecoder.Create(new Uri(source),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        double scale = Math.Min(1,Math.Min(300.0/frame.PixelWidth,200.0/frame.PixelHeight));
        var image = new TransformedBitmap(frame,new ScaleTransform(scale,scale));
        string name = Guid.NewGuid().ToString("N") + ".png";
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(ImageDirectory,name));
        encoder.Save(stream);
        return name;
    }

    private static void TryDeleteFile(string file)
    {
        try { File.Delete(Path.Combine(ImageDirectory,Path.GetFileName(file))); }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }
    private static void DeleteUnusedPhoto(string photo)
    {
        if (photo is "picture.png" or "icon.png" or "icon.jpg" or "icon.ico") return;
        try
        {
            if (Database.Query("SELECT id FROM products WHERE photo=@p0",photo).Rows.Count == 0) TryDeleteFile(photo);
        }
        catch (Exception ex) { Debug.WriteLine(ex); }
    }

    private void RefreshProducts()
    {
        products = Database.Query("SELECT * FROM v_products ORDER BY id");
        RenderProducts();
    }

    private void DeleteProduct()
    {
        RequireAdmin();
        var row = SelectedProduct ?? throw new ArgumentException("Выберите товар.");
        if (Database.Query("SELECT order_id FROM order_items WHERE product_id=@p0",Int(row,"id")).Rows.Count > 0)
            throw new InvalidOperationException("Товар присутствует в заказе. Удаление запрещено.");
        if (!Confirm("Удалить товар «"+Text(row,"name")+"» без возможности отмены?")) return;
        using var connection = Database.Open();
        using var tx = Database.BeginTransaction(connection);
        Database.Execute(connection,tx,"DELETE FROM products WHERE id=@p0",Int(row,"id"));
        tx.Commit();
        if (!string.IsNullOrEmpty(Text(row,"photo"))) DeleteUnusedPhoto(Text(row,"photo"));
        RefreshProducts();
        Info("Товар удалён.");
    }

    private static string OrderArticles(int id)
    {
        var rows = Database.Query("SELECT p.article,i.quantity FROM order_items i JOIN products p ON p.id=i.product_id WHERE i.order_id=@p0 ORDER BY p.id",id);
        return string.Join("; ",rows.AsEnumerable().Select(r => Text(r,"article")+", "+Text(r,"quantity")));
    }

    private static string DateText(DataRow row,string c) => row.IsNull(c) ? "Не указана" : Convert.ToDateTime(row[c]).ToString("dd.MM.yyyy");

    private void ShowOrders()
    {
        if (!CanManage) throw new InvalidOperationException("Нет доступа к заказам.");
        var orders = Database.Query("SELECT * FROM v_orders ORDER BY id");
        var page = Page("Заказы");
        var toolbar = new WrapPanel();
        toolbar.Children.Add(Button("Назад к товарам",ShowProducts));
        toolbar.Children.Add(Button("Выход",ShowLogin));
        var list = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(12) };
        DataRow? Selected() => (list.SelectedItem as ListBoxItem)?.Tag as DataRow;
        if (IsAdmin)
        {
            toolbar.Children.Add(Button("Добавить заказ",() => EditOrder(null)));
            toolbar.Children.Add(Button("Изменить заказ",() => EditOrder(Selected() ?? throw new ArgumentException("Выберите заказ."))));
            toolbar.Children.Add(Button("Удалить заказ",() => DeleteOrder(Selected())));
            list.MouseDoubleClick += (_, _) => { if (Selected() != null) Guard(() => EditOrder(Selected())); };
            list.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && Selected() != null) Guard(() => EditOrder(Selected())); };
        }
        DockPanel.SetDock(toolbar,Dock.Top);
        page.Children.Add(toolbar);
        foreach (DataRow row in orders.Rows)
        {
            var card = new Grid { Margin = new Thickness(5) };
            card.ColumnDefinitions.Add(new ColumnDefinition());
            card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            var details = new StackPanel { Margin = new Thickness(8) };
            details.Children.Add(Label("Заказ № " + Text(row,"id"),18,true));
            details.Children.Add(Label("Артикулы и количество: " + OrderArticles(Int(row,"id"))));
            details.Children.Add(Label("Статус: " + Text(row,"status") + " | Пункт выдачи: " + Text(row,"address")));
            details.Children.Add(Label("Дата заказа: " + DateText(row,"order_date") + " | Дата выдачи: " + DateText(row,"delivery_date")));
            details.Children.Add(Label("Пользователь: " + Text(row,"full_name")));
            card.Children.Add(details);
            var code = Label("Код получения\n" + Text(row,"pickup_code"),17,true);
            code.TextAlignment = TextAlignment.Center;
            code.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(code,1);
            card.Children.Add(code);
            list.Items.Add(new ListBoxItem { Tag = row, Content = new Border { BorderBrush = BrushFor("Secondary"), BorderThickness = new Thickness(1), Child = card } });
        }
        page.Children.Add(list);
    }

    /// <summary>Обновляет заказ и его позиции в общей транзакции.</summary>
    private void EditOrder(DataRow? row)
    {
        RequireAdmin();
        var (dialog,fields) = Editor(row == null ? "Добавление заказа" : "Редактирование заказа");
        int? GetId(string c) => row == null ? null : Int(row,c);
        if (row != null) Field(fields,"Номер заказа",new TextBox { Text = Text(row,"id"), IsReadOnly = true });
        var article = Field(fields,"Артикул и количество (пример: ABC, 2; DEF, 1)",new TextBox { Text = row == null ? "" : OrderArticles(Int(row,"id")), TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 60 });
        var status = Field(fields,"Статус заказа",Lookup("order_statuses","name",GetId("status_id")));
        var pickup = Field(fields,"Адрес пункта выдачи",Lookup("pickup_points","address",GetId("pickup_id")));
        var orderDate = Field(fields,"Дата заказа",new DatePicker { SelectedDate = row == null ? DateTime.Today : row.IsNull("order_date") ? null : Convert.ToDateTime(row["order_date"]) });
        var delivery = Field(fields,"Дата выдачи",new DatePicker { SelectedDate = row == null ? DateTime.Today : Convert.ToDateTime(row["delivery_date"]) });
        var customer = Field(fields,"Пользователь",Lookup("users","full_name",GetId("user_id")));
        var code = Field(fields,"Код получения",new TextBox { Text = row == null ? "" : Text(row,"pickup_code") });
        fields.Children.Add(Label("Доступные артикулы: " + string.Join(", ",Database.Query("SELECT article FROM products ORDER BY article").AsEnumerable().Select(r => Text(r,"article")))));
        fields.Children.Add(Button("Сохранить", () =>
        {
            RequireAdmin();
            if (!orderDate.SelectedDate.HasValue || !delivery.SelectedDate.HasValue) throw new ArgumentException("Укажите обе корректные даты.");
            if (delivery.SelectedDate.Value < orderDate.SelectedDate.Value) throw new ArgumentException("Дата выдачи не может предшествовать дате заказа.");
            var items = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in Required(article,"Артикул").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(value => value.Trim()).Where(value => value.Length > 0))
            {
                var parts = item.Split(',').Select(value => value.Trim()).ToArray();
                if (parts.Length != 2 || parts[0].Length == 0 || !int.TryParse(parts[1],out int amount) || amount <= 0) throw new ArgumentException("Введите позиции в формате АРТИКУЛ, количество; количество должно быть положительным.");
                if (items.ContainsKey(parts[0])) throw new ArgumentException("Артикул повторяется: " + parts[0]);
                items.Add(parts[0], amount);
            }
            if (items.Count == 0) throw new ArgumentException("Добавьте хотя бы одну позицию заказа.");
            using var connection = Database.Open();
            using var tx = Database.BeginTransaction(connection, IsolationLevel.Serializable);
            int id = row == null ? Database.NextId(connection,tx,"orders") : Int(row,"id");
            var args = new object?[] {orderDate.SelectedDate.Value.Date,delivery.SelectedDate.Value.Date,SelectedId(pickup),SelectedId(customer),ParseInt(code,"Код получения"),SelectedId(status),id};
            string sql = row == null ? "INSERT INTO orders(order_date,delivery_date,pickup_id,user_id,pickup_code,status_id,id) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6)" : "UPDATE orders SET order_date=@p0,delivery_date=@p1,pickup_id=@p2,user_id=@p3,pickup_code=@p4,status_id=@p5 WHERE id=@p6";
            if (Database.Execute(connection,tx,sql,args) != 1) throw new InvalidOperationException("Заказ не найден.");
            Database.Execute(connection,tx,"DELETE FROM order_items WHERE order_id=@p0",id);
            foreach (var item in items)
            {
                using var cmd = Database.Command(connection,"SELECT id FROM products WHERE article=@p0",tx,item.Key);
                var productId = cmd.ExecuteScalar();
                if (productId == null) throw new ArgumentException("Не найден артикул " + item.Key);
                Database.Execute(connection,tx,"INSERT INTO order_items(order_id,product_id,quantity) VALUES(@p0,@p1,@p2)",id,productId,item.Value);
            }
            tx.Commit();
            dialog.DialogResult = true;
        }));
        fields.Children.Add(Button("Назад / отмена",() => dialog.DialogResult = false));
        if (dialog.ShowDialog() == true)
        {
            ShowOrders();
            Info("Заказ сохранён.");
        }
    }

    private void DeleteOrder(DataRow? row)
    {
        RequireAdmin();
        if (row == null) throw new ArgumentException("Выберите заказ.");
        if (!Confirm("Удалить заказ № "+Text(row,"id")+" и все его позиции?")) return;
        using var connection = Database.Open();
        using var tx = Database.BeginTransaction(connection);
        Database.Execute(connection,tx,"DELETE FROM orders WHERE id=@p0",Int(row,"id"));
        tx.Commit();
        ShowOrders();
        Info("Заказ удалён.");
    }
}
