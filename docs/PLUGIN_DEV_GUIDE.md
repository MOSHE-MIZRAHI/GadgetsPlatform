# מדריך פיתוח תוספים

המדריך מסביר איך בונים גאדג'ט חדש לפלטפורמה. יש שתי דרכים:

| סוג | מתאים ל... | שפה | דוגמה מוכנה |
|---|---|---|---|
| **DLL** (`"type": "dotnet"`) | גישה למערכת: מוני ביצועים, קבצים, Win32, WinRT | C# ו-WPF | `templates/DotnetGadget/` |
| **HTML/JS** (`"type": "web"`) | תצוגה, עיצוב חופשי, נתונים מהרשת | HTML, CSS, JavaScript | `templates/WebGadget/` |

כל 38 הגאדג'טים המובנים בנויים באותו ממשק בדיוק.

### ערכת הפיתוח

את כל מה שצריך מקבלים יחד עם התוכנה, בלי קוד המקור שלה:

- **בתוך קובץ ה-zip של ההורדה:** התיקייה `PluginDevKit`.
- **מתוך התוכנה:** לוח הבקרה ← גאדג'טים ← **📘 ערכת פיתוח תוספים**. התיקייה נפרסת במחשב ונפתחת, יחד עם המדריך הזה.

בערכה יש:

```
PluginDevKit\
├─ Gadgets.Sdk.dll        הממשק שכל תוסף DLL מפנה אליו
├─ templates\DotnetGadget  תבנית C# מוכנה לבנייה
├─ templates\WebGadget     תבנית HTML מוכנה להעתקה
└─ המדריך הזה (HTML ו-Markdown)
```

---

## 1. איפה שמים תוסף

כל תוסף הוא תיקייה עם קובץ `manifest.json`, בתוך:

```
%AppData%\GadgetsPlatform\plugins\<שם-התוסף>\
```

הדרך המהירה להגיע לשם: אייקון המגש ← **פתיחת תיקיית התוספים**. אחרי העתקת התיקייה: אייקון המגש ← **טעינת תוספים מחדש**, והגאדג'ט יופיע בלוח הבקרה תחת "גאדג'טים". אין צורך להפעיל את התוכנה מחדש.

**התקנה בגרירה:** אפשר גם לארוז את תיקיית התוסף כקובץ zip (ה-manifest בשורש ה-zip, או בתיקייה אחת בתוכו) ולגרור אותו לחלון לוח הבקרה. התוכנה בודקת את ה-manifest, פורסת לתיקיית התוספים וטוענת מיד. כך מפיצים תוסף למשתמשים אחרים.

כמה גאדג'טים יכולים לחלוק DLL אחד: במקום `manifest.json` אחד, שמים כמה קבצים בשם `<id>.gadget.json` באותה תיקייה (כך בנויה חבילת הליבה).

---

## 2. manifest.json

```json
{
  "id": "my-counter",
  "name": "מונה לחיצות",
  "description": "מונה שנשמר בין הפעלות",
  "version": "1.0.0",
  "author": "השם שלכם",
  "icon": "🔢",
  "category": "שלי",
  "type": "dotnet",
  "entry": "MyCompany.MyGadget.dll",
  "className": "MyCompany.MyGadget.CounterGadget",
  "sdkVersion": "1.0",
  "defaultWidth": 180,
  "defaultHeight": 140,
  "minWidth": 140,
  "minHeight": 110,
  "allowMultiple": true,
  "permissions": [],
  "options": [ { "key": "bigFont", "label": "ספרות גדולות", "default": false } ]
}
```

| שדה | חובה | הסבר |
|---|---|---|
| `id` | כן | מזהה ייחודי, אותיות קטנות באנגלית ומקפים. משמש לשמירת הגדרות, אל תשנו אותו אחרי הפצה. |
| `name`, `description` | כן | מה שהמשתמש רואה בלוח הבקרה (בעברית). |
| `icon` | לא | אמוג'י אחד. |
| `category` | לא | קבוצה בלוח הבקרה. |
| `type` | כן | `dotnet` או `web`. |
| `entry` | כן | שם קובץ ה-DLL, או קובץ ה-HTML הראשי. |
| `className` | ל-DLL | השם המלא של המחלקה שמממשת `IGadget`. אם חסר, המארח לוקח את המחלקה הראשונה שמממשת. |
| `sdkVersion` | כן | `"1.0"`. המארח מסרב לטעון תוסף עם גרסה ראשית אחרת. |
| `defaultWidth/Height` | לא | גודל בסיס ביחידות WPF (לפני שינוי גודל של המשתמש). |
| `minWidth/Height`, `maxWidth/Height` | לא | גבולות ל-`RequestSize`. |
| `allowMultiple` | לא | האם אפשר לפתוח כמה בועות מאותו גאדג'ט (לכל אחת הגדרות משלה). |
| `defaultOpacity` | לא | שקיפות במנוחה לבועה חדשה, בין 0.2 ל-1 (ברירת מחדל 0.6). |
| `permissions` | לא | ראו סעיף 5. |
| `options` | לא | מתגים שיופיעו בלוח ההגדרות של הבועה. ב-DLL אפשר גם דרך `IHasGadgetOptions`. |

---

## 3. תוסף DLL (C#)

### מתחילים מהתבנית

```
templates/DotnetGadget/
├─ MyGadget.csproj     הגדרות הפרויקט (חשוב: EnableDynamicLoading, וה-SDK עם Private=false)
├─ CounterGadget.cs    הגאדג'ט עצמו
└─ manifest.json
```

1. מעתיקים את התיקייה ומשנים שמות (`MyCompany.MyGadget`, `id`, `className`).
2. `dotnet build -c Release`
3. מעתיקים את תוכן `bin\Release\net8.0-windows10.0.19041.0\` לתיקיית התוספים (בלי `Gadgets.Sdk.dll`; הוא מגיע מהמארח).

התבנית בערכה כבר מפנה ל-`Gadgets.Sdk.dll` שבשורש הערכה. אם מעבירים את תיקיית התבנית למקום אחר, מעדכנים את `HintPath` בקובץ ה-csproj. צריך [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) כדי לבנות.

> **חובה:** ה-SDK צריך להיות מוגדר `Private=false` ו-`ExcludeAssets=runtime`. אם עותק של `Gadgets.Sdk.dll` יגיע עם התוסף, המארח לא יזהה את `IGadget` (שני עותקים של אותו טיפוס).

### מחזור החיים

```
Initialize(context) → CreateView() → OnActivated()/OnDeactivated() שוב ושוב → Dispose()
```

כל הקריאות מגיעות על חוט הממשק. מומלץ לרשת מ-`GadgetBase`, ששומר את ה-`Context` ונותן מימוש ריק לשאר.

```csharp
public sealed class CounterGadget : GadgetBase
{
    public override FrameworkElement CreateView()
    {
        var count = Context.Settings.Get("count", 0);
        var text = new TextBlock { Text = count.ToString(), FontSize = 32 };
        text.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Text);
        return text;
    }
}
```

### ה-Host API: `IGadgetContext`

| חבר | מה עושה |
|---|---|
| `Settings.Get<T>(key, default)` / `Set(key, value)` / `Remove` | הגדרות מתמידות לכל בועה (JSON). נשמרות לדיסק אוטומטית. |
| `DataDirectory` | תיקייה פרטית של הבועה לקבצים גדולים יותר. |
| `PluginDirectory` | התיקייה שממנה התוסף נטען (למשאבים כמו תמונות). |
| `Log.Info/Warn/Error` | כתיבה ליומן של התוכנה (אייקון המגש ← יומן). |
| `Dispatcher` | ה-Dispatcher של הממשק, לעדכון מחוט רקע. |
| `IsActive` | האם הבועה ערה (ריחוף או מגע). |
| `IsHostHidden` | האם המשתמש הסתיר את כל הבועות. כדאי לדלג על דגימות בזמן הזה. |
| `HasPermission(name)` | האם ההרשאה הוצהרה ב-manifest. |
| `GetService<T>()` | שירותים משותפים של המארח, למשל `ISystemInfoService` (מעבד וזיכרון, דגימה אחת לכל הגאדג'טים). |
| `RequestSize(w, h)` | בקשה לשנות את גודל הבסיס של הבועה (בגבולות ה-manifest). |

### עיצוב וערכות נושא

- צבעים: `SetResourceReference(property, ThemeKeys.X)` עם `Text`, `SubtleText`, `Accent`, `ControlFill`, `Track`, `Danger`. כך הגאדג'ט מתעדכן מיד כשהמשתמש מחליף ערכת נושא.
- סגנונות של המארח: `Application.Current.TryFindResource("BubbleSlider")`, וגם `BubbleButton`, `BubbleToggle`, `BubblePill`.
- הבועה היא RTL. מספרים וטקסט באנגלית: `FlowDirection = LeftToRight` על האלמנט עצמו.
- גודל: תכננו לפי `defaultWidth/Height`. המשתמש יכול להגדיל ולהקטין (60%–250%), והמארח מגדיל את התוכן אוטומטית.

### התנהגות בתוך הבועה

| מאפיין מצורף | הסבר |
|---|---|
| `BubbleUi.SetRevealOnActive(el, true)` | האלמנט מופיע רק כשהבועה ערה (כפתורים, עריכה). |
| `BubbleUi.SetNoDrag(el, true)` | לחיצה על האלמנט לא גוררת את הבועה (רשימות, גרירת קבצים). כפתורים, מחוונים ותיבות טקסט כבר מוחרגים. |

תיבות טקסט עובדות כרגיל: לחיצה עליהן מעבירה את המקלדת לבועה.

### מתגים בלוח ההגדרות של הבועה

```csharp
public sealed class MyGadget : GadgetBase, IHasGadgetOptions
{
    public IReadOnlyList<GadgetToggleOption> Options { get; } = [new("showSeconds", "הצגת שניות")];
    public void OnOptionChanged(string key, bool value) { /* הערך כבר נשמר ב-Settings */ }
}
```

### ביצועים

- טיימרים: `DispatcherTimer` במרווח הגדול ביותר שעדיין נראה טוב (שנייה לנתונים חיים, דקה לדיסקים).
- עבודה כבדה (WMI, רשת, קבצים): `Task.Run` או `async`, ואז עדכון הממשק.
- עוצרים טיימרים ב-`Dispose`, וכדאי לדלג על עבודה כש-`IsHostHidden`.

### קריסות

חריגה שנזרקת מקוד התוסף לא מפילה את התוכנה: הבועה מציגה הודעת שגיאה עם כפתור להפעלה מחדש של הגאדג'ט, והפרטים נכתבים ליומן. כל תוסף DLL נטען בהקשר טעינה משלו (`AssemblyLoadContext`), כך שתלויות של תוספים שונים לא מתנגשות.

---

## 4. תוסף HTML/JS

```
templates/WebGadget/
├─ manifest.json   "type": "web", "entry": "index.html"
└─ index.html
```

התוסף רץ ב-WebView2 בתוך הבועה, מכתובת פרטית (`https://<id>.gadget.local/`). הרקע צריך להיות שקוף (`background: transparent`) כדי שהזכוכית תיראה.

### ה-API בצד JavaScript: `window.gadget`

```js
const n = await gadget.settings.get('clicks', 0);   // קריאה
await gadget.settings.set('clicks', n + 1);         // שמירה
gadget.log('הודעה ליומן');
gadget.onActivated(() => document.body.classList.add('active'));
gadget.onDeactivated(() => document.body.classList.remove('active'));
gadget.onOptionChanged((key, value) => { /* מתג מ-"options" ב-manifest */ });
gadget.instanceId;  // מזהה הבועה
gadget.manifest;    // תוכן ה-manifest
```

### צבעי ערכת הנושא (משתני CSS)

`--gadget-text`, `--gadget-subtle`, `--gadget-accent`, `--gadget-track`, `--gadget-control`. מתעדכנים אוטומטית בהחלפת ערכה.

### רשת

בלי ההרשאה `network`, כל בקשה לכתובת חיצונית נחסמת. קבצים מקומיים מתיקיית התוסף תמיד זמינים.

---

## 5. הרשאות

התוסף מצהיר מה הוא צריך, והמשתמש רואה את הרשימה בלוח ההגדרות של הבועה.

| הרשאה | משמעות |
|---|---|
| `system.performance` | נתוני ביצועים: מעבד, זיכרון, דיסק, טמפרטורות |
| `clipboard` | קריאה וכתיבה של לוח ההעתקה |
| `network` | גישה לרשת (פינג, HTTP). בתוסף web: בלעדיה הרשת חסומה |
| `media` | שליטה בנגני מדיה |
| `power` | כיבוי, הפעלה מחדש, נעילה, תוכניות חשמל |
| `audio` | התקני שמע ועוצמת קול |
| `display` | בהירות מסכים |
| `privacy` | זיהוי שימוש במיקרופון ובמצלמה |
| `filesystem` | קבצים מחוץ לתיקיית הנתונים של התוסף |

הרשאה לא מוכרת גורמת לשגיאת טעינה. בדקו `Context.HasPermission(...)` לפני שימוש, והציגו הודעה ברורה אם חסרה.

---

## 6. רשימת בדיקה לפני הפצה

- [ ] `id` ייחודי, ו-`sdkVersion` הוא `"1.0"`.
- [ ] בתיקייה אין `Gadgets.Sdk.dll`.
- [ ] כל הטקסטים בעברית, ומספרים מוצגים משמאל לימין.
- [ ] הגאדג'ט נראה טוב בכל 7 ערכות הנושא ובגדלים 60% ו-200%.
- [ ] טיימרים נעצרים ב-`Dispose`, ואין עבודה כבדה על חוט הממשק.
- [ ] ההרשאות ב-manifest הן רק מה שבאמת צריך.
