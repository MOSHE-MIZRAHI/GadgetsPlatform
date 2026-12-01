# ארכיטקטורה: פלטפורמת גאדג'טים צפים ל-Windows

מסמך קצר שמסביר איך הפרויקט בנוי ולמה. מעודכן לשלב 2 (מנוע הבועות).

## בחירות טכנולוגיות

| נושא | בחירה | למה |
|---|---|---|
| שפה ומסגרת | C# עם WPF על .NET 8 | גישה ישירה ל-Win32 ול-WinRT (GSMTC, חשמל, שמע), שקיפות אמיתית, צריכת משאבים נמוכה, תוספים כ-DLL בלי שכבות ביניים |
| מערכות הפעלה | Windows 10 (1809 ומעלה) ו-Windows 11 | `net8.0-windows10.0.19041.0` נותן גישה ל-API של WinRT שנצטרך בשלב 3 |
| זכוכית | ברירת מחדל: זכוכית מצוירת ב-WPF (מילוי שקוף-למחצה, ברק ומסגרת). טשטוש DWM (Acrylic/Blur) זמין כמצב ניסיוני | בחלון שקוף של WPF הטשטוש של DWM מצויר על כל המלבן ומתעלם מחיתוך הפינות, כך שהבועה נראית מרובעת (נמצא בבדיקה הראשונה) |
| תוספי web | WebView2 (`WebView2CompositionControl`) | הפקד הרגיל לא מצויר בחלון שקוף; גרסת ה-Composition כן |
| שפה בממשק | עברית, RTL, כל המחרוזות ב-`Resources/Strings.resx` | מאפשר להוסיף שפות בעתיד בלי לגעת בקוד |

## מבנה התיקיות

```
GadgetsPlatform/
├─ GadgetsPlatform.sln
├─ Directory.Build.props            הגדרות משותפות (TFM, Nullable וכו')
├─ docs/ARCHITECTURE.md             המסמך הזה
├─ src/
│  ├─ Gadgets.Sdk/                  ערכת הפיתוח לתוספים (ממשקים בלבד)
│  │  ├─ IGadget.cs, GadgetBase.cs  החוזה של גאדג'ט
│  │  ├─ IGadgetContext.cs          ה-Host API שהגאדג'ט מקבל
│  │  ├─ GadgetManifest.cs          קריאה ואימות של manifest.json
│  │  ├─ GadgetPermissions.cs       רשימת ההרשאות
│  │  ├─ BubbleUi.cs                NoDrag, RevealOnActive
│  │  └─ Services/                  שירותי מערכת משותפים (ISystemInfoService)
│  └─ Gadgets.Host/                 המארח (Gadgets.exe)
│     ├─ App.xaml(.cs)              הפעלה, מופע יחיד, בידוד קריסות
│     ├─ Bubbles/                   BubbleWindow (חלון הבועה), BubbleManager
│     ├─ Plugins/                   PluginCatalog, PluginLoadContext, GadgetContext, WebGadget
│     ├─ Interop/                   Win32: זכוכית, שכבת שולחן עבודה, מסך מלא, קיצור מקלדת
│     ├─ Settings/                  הגדרות מארח והגדרות לכל בועה (JSON)
│     ├─ Services/                  יומן, שירות מידע מערכת
│     ├─ Tray/                      אייקון המגש, הפעלה עם Windows
│     ├─ Panel/                     לוח הבקרה (חלון התוכנה)
│     ├─ Themes/                    Glass.xaml (סגנונות) ו-ThemeManager (ערכות נושא)
│     └─ Resources/Strings.resx     כל הטקסטים בעברית
├─ plugins/
│  └─ SystemMonitor/                גאדג'ט מעבד וזיכרון (DLL, נבנה כמו תוסף חיצוני)
└─ plugins-web/
   └─ simple-clock/                 דוגמה לתוסף HTML/JS
```

גאדג'טי הליבה (שלב 3) נמצאים בפרויקט אחד, `plugins/Core/`, עם תיקייה לכל תחום
(Media, Power, Audio, Awake, Privacy, Display), עזרים משותפים ב-`Common/`, וקובץ `manifests/<id>.gadget.json` לכל גאדג'ט.

אחרי בנייה, תיקיית הפלט נראית כך:

```
Gadgets.exe
Gadgets.Sdk.dll
plugins/
  system-monitor/   manifest.json + Gadgets.Plugins.SystemMonitor.dll
  core/             7 קובצי *.gadget.json + Gadgets.Plugins.Core.dll
  simple-clock/     manifest.json + index.html
```

## איך זה עובד

### הבועה (BubbleWindow)
חלון WPF בלי מסגרת, עם `AllowsTransparency`. השכבות מלמטה למעלה: מילוי זכוכית, מסגרת זוהרת (מופיעה בהתעוררות), תוכן הגאדג'ט, גלגל שיניים, לוח הגדרות, לוח שגיאה.

- **שקיפות והתעוררות:** לכל בועה `IdleOpacity` משלה (20%–100%). ריחוף עכבר או מגע מעלים ל-100% באנימציה של 180ms, ויציאה מחזירה ב-450ms. במגע אין "יציאה", לכן הבועה נרדמת אחרי 4 שניות בלי מגע.
- **גרירה:** מימוש עצמאי (לא `DragMove`) שעובד גם בעכבר וגם במגע, בפיקסלים פיזיים, כך שמעבר בין מסכים עם DPI שונה עובד. לחיצה על כפתור, שדה טקסט או מחוון לא מתחילה גרירה.
- **הצמדה:** בזמן גרירה הבועה נצמדת לקצות אזור העבודה ולבועות אחרות (ניתן לכבות מהמגש).
- **לחיצה לא גונבת פוקוס:** הבועה מחזירה `MA_NOACTIVATE`, אלא אם לוחצים על שדה טקסט.
- **הגדרות בתוך הבועה:** גלגל שיניים (בהתעוררות), לחיצה ימנית או לחיצה ארוכה (650ms). אם הבועה קטנה, היא גדלה זמנית ללוח וחוזרת לגודלה בסגירה. הסרה דורשת לחיצה שנייה תוך 3 שניות.
- **Alt+F4 לא סוגר בועה.** הסרה רק דרך הלוח.

- **גודל:** לכל בועה `Scale` משלה (60%–250%), מידית בפינה או ממחוון בהגדרות. החלון = גודל בסיס × קנה מידה, ותוכן הגאדג'ט מוגדל ב-`LayoutTransform`, כך שכל גאדג'ט נראה נכון בכל גודל בלי קוד מיוחד.
- **מיקום לבועה חדשה:** סריקה של אזור העבודה מימין למעלה עד מקום שלא חופף לאף בועה (עם מרווח).

### לוגו
`Resources/app.ico` (נוצר מ-`Resources/logo.svg`, "בועה ומד"): אייקון ה-EXE, המגש, חלון לוח הבקרה ועמוד האודות (`AppIcon.cs`).

### ערכות נושא
`Themes/ThemeManager.cs` מגדיר 7 ערכות. ההחלה מחליפה מברשות במשאבי האפליקציה, וכל מה שמשתמש בהן דרך `DynamicResource` מתעדכן מיד.
גאדג'ט DLL משייך צבעים עם `SetResourceReference` ומפתחות מ-`Gadgets.Sdk.ThemeKeys` (Text, SubtleText, Accent, ControlFill, Track, Danger).
תוסף HTML מקבל משתני CSS: `--gadget-text`, `--gadget-subtle`, `--gadget-accent`, `--gadget-track`, `--gadget-control`.

### לוח הבקרה
`Panel/ControlPanelWindow.cs`: חלון התוכנה, נפתח בלחיצה על אייקון המגש. עמודים: גאדג'טים (הוספה, הצגה, איפוס גודל, הסרה), ערכות נושא, הגדרות כלליות (כולל אפקט זכוכית ומצב שולחן עבודה), אודות ומיקומי קבצים. סגירה משחררת את החלון מהזיכרון. עמוד ההגדרות כולל גם בחירת קיצורי מקלדת (`Services/HotkeyService.cs`, `Interop/HotkeyGesture.cs`) ומצב חיסכון בזיכרון.

### שכבות
- **תמיד עליון:** `Topmost`, ובנוסף המנהל מחזק את זה כל 3 שניות (אפליקציות אחרות עלולות לדחוף את עצמן מעל).
- **שולחן עבודה בלבד (ברירת מחדל: DesktopOwner):** הבועה הופכת לחלון בבעלות חלון שולחן העבודה שמחזיק את האייקונים (Progman או WorkerW). כך היא מעל האייקונים, מתחת לאפליקציות, ונשארת גלויה ב-Win+D, בדיוק כמו גאדג'טים של Windows 7.
- **חלופה (BottomMost):** אם חלון שולחן העבודה לא נמצא, או אם מגדירים `"DesktopStrategy": "BottomMost"` ב-settings.json, הבועה נדחפת לתחתית ומורמת זמנית כששולחן העבודה מקבל פוקוס.
- **Explorer עלה מחדש:** המארח מקבל `TaskbarCreated` ומחבר מחדש. אם בועה נהרסה בגלל זה, היא נוצרת מחדש (עד 3 פעמים בדקה).
- **מסך מלא:** כשמשחק, וידאו או מצגת במסך מלא, בועות "תמיד עליון" מוסתרות (ניתן לכבות מהמגש).

### תוספים
כל תוסף בתיקייה משלו עם `manifest.json`. תיקייה יכולה להכיל גם כמה קבצים בשם `<id>.gadget.json`:
כל אחד מהם גאדג'ט נפרד, וכולם חולקים את אותו DLL (נטען פעם אחת). כך בנויה חבילת הליבה.
המארח סורק שתי תיקיות:
1. המובנים: `plugins\` ליד `Gadgets.exe` בבנייה רגילה. בגרסת ה-EXE היחיד הם ארוזים בתוכו כ-zip ונפרסים ל-`%LocalAppData%\GadgetsPlatform\builtin\<טביעה>\` (`Plugins/BuiltInPlugins.cs`)
2. `%AppData%\GadgetsPlatform\plugins\` (של המשתמש; מנצחת כשיש אותו id)

דוגמה ל-manifest:

```jsonc
{
  "id": "system-monitor",          // ייחודי, אותיות קטנות ומקפים
  "name": "מעבד וזיכרון",
  "description": "עומס מעבד ושימוש בזיכרון בזמן אמת",
  "version": "1.0.0",
  "icon": "📊",
  "category": "ניטור",
  "type": "dotnet",                // או "web"
  "entry": "Gadgets.Plugins.SystemMonitor.dll",   // ב-web: index.html
  "className": "Gadgets.Plugins.SystemMonitor.CpuRamGadget",  // רשות
  "sdkVersion": "1.0",
  "defaultWidth": 230, "defaultHeight": 150,
  "minWidth": 160, "minHeight": 120,
  "allowMultiple": false,
  "permissions": [ "system.performance" ]
}
```

**תוסף DLL:** מממש `IGadget` (או יורש מ-`GadgetBase`). נטען ב-`AssemblyLoadContext` נפרד כדי שתלויות של תוספים לא יתנגשו. `Gadgets.Sdk` ו-WPF משותפים עם המארח. מומלץ לבנות את התצוגה בקוד ולא ב-XAML (משאבי `pack://` מהקשר טעינה נפרד לא תמיד נמצאים).

```csharp
public sealed class MyGadget : GadgetBase
{
    public override FrameworkElement CreateView()
    {
        var count = Context.Settings.Get("clicks", 0);
        var btn = new Button { Content = $"נלחץ {count} פעמים" };
        btn.Click += (_, _) => { count++; Context.Settings.Set("clicks", count); btn.Content = $"נלחץ {count} פעמים"; };
        return btn;
    }
}
```

**מתגים בלוח ההגדרות:** תוסף יכול להוסיף מתגים משלו ללוח ההגדרות של הבועה, דרך `"options"` ב-manifest
(`[{ "key": "showSeconds", "label": "הצגת שניות", "default": false }]`) או, בתוסף DLL, דרך מימוש `IHasGadgetOptions`.
הערך נשמר אוטומטית בהגדרות הבועה.

**תוסף web:** קובץ HTML שרץ ב-WebView2 בכתובת `https://<id>.gadget.local/`. המארח מזריק `window.gadget`:

```js
const v = await gadget.settings.get('key', defaultValue);
await gadget.settings.set('key', value);
gadget.log('הודעה');
gadget.onActivated(() => { /* הבועה התעוררה */ });
gadget.onDeactivated(() => { /* חזרה למנוחה */ });
gadget.onOptionChanged((key, value) => { /* מתג מ-"options" השתנה */ });
```

בלי הרשאת `network`, כל בקשה לכתובת חיצונית נחסמת. חלונות קופצים חסומים תמיד. F12 פותח כלי פיתוח.

### Host API (`IGadgetContext`)
| חבר | מה עושה |
|---|---|
| `Settings` | מפתח-ערך מתמיד לכל בועה (JSON, נשמר אוטומטית) |
| `DataDirectory` | תיקייה פרטית לקבצים של הבועה |
| `Log` | יומן, נכתב ל-host.log עם שם התוסף |
| `IsActive`, `OnActivated/OnDeactivated` | מצב התעוררות |
| `GetService<T>()` | שירותי מערכת. דורש את ההרשאה המוצהרת, אחרת `UnauthorizedAccessException` |
| `RequestSize(w, h)` | שינוי גודל הבועה בגבולות ה-manifest |
| `BubbleUi.RevealOnActive` | אלמנט שמופיע רק בהתעוררות |
| `BubbleUi.NoDrag` | אלמנט שלחיצה עליו לא גוררת את הבועה |
| `IHasGadgetOptions` | הגאדג'ט מוסיף מתגים משלו ללוח ההגדרות של הבועה (הערך נשמר אוטומטית) |
| `ISystemInfoService.TrackCpuSpeed` | מבקש דגימת מהירות מעבד (GHz). נדגמת רק כשיש בקשה פעילה |

### הרשאות
`system.performance`, `clipboard`, `network`, `media`, `power`, `audio`, `display`, `privacy`, `filesystem`. התוסף מצהיר ב-manifest, המשתמש רואה את הרשימה בלוח ההגדרות של הבועה, והמארח חוסם שירותים שלא הוצהרו. תוסף DLL הוא קוד .NET מלא, ולכן ההרשאות הן שקיפות ובקרה על ה-API של המארח, לא ארגז חול. תוספי web כן מוגבלים בפועל.

### בידוד קריסות
- כל קריאה לקוד של תוסף (אתחול, יצירת תצוגה, התעוררות) עטופה. חריגה מציגה לוח שגיאה בתוך אותה בועה, עם כפתור "הפעלה מחדש".
- חריגה לא מטופלת בחוט הממשק מזוהה לפי מחסנית הקריאות ומנותבת לבועות של אותו תוסף. המארח ושאר הבועות ממשיכים לרוץ.
- שירותים משותפים קוראים לכל מנוי בנפרד, כך שתוסף אחד שקורס לא עוצר עדכונים לאחרים.

### הגדרות
- `%AppData%\GadgetsPlatform\settings.json`: מיקום, גודל, שקיפות, שכבה ונעילה של כל בועה, ואפשרויות כלליות.
- `%AppData%\GadgetsPlatform\gadgets\<InstanceId>.json`: ההגדרות של כל בועה.
- שמירה מושהית (חצי שנייה) ואטומית (קובץ זמני ואז החלפה). קובץ פגום נשמר בצד בשם `.corrupt-<תאריך>`.
- ייצוא וייבוא מהמגש: קובץ JSON אחד שכולל הכל.
- יומן: `%LocalAppData%\GadgetsPlatform\logs\host.log`.

אפשרויות שאין להן עדיין מתג במגש (עורכים ב-settings.json כשהתוכנה סגורה):
`"Glass": "Auto" | "Acrylic" | "Blur" | "None"`, `"DesktopStrategy": "DesktopOwner" | "BottomMost"`, `"TouchIdleSeconds": 4`, `"SnapDistance": 14`.

## גאדג'טי הליבה (שלב 3)

| גאדג'ט | איך זה עובד |
|---|---|
| נגן מדיה | GSMTC (`Windows.Media.Control`): כל הנגנים שנרשמים ל-Windows, כולל דפדפנים. מיקום ההתקדמות מוערך בין עדכונים. אם אין נגן רשום או שהפקודה נכשלת, נשלח מקש מדיה גלובלי (`VK_MEDIA_*`) |
| מצב צריכת חשמל | Windows 11: `PowerSetUserConfiguredAC/DCPowerMode` (נשמר בנפרד לחשמל ולסוללה) + `PowerSetActiveOverlayScheme`. Windows 10: מחוון המצב (overlay) למקור הנוכחי. אין מחוון: תוכניות קלאסיות, שחלות על שני המקורות |
| כיבוי והפעלה | `LockWorkStation` מיידי. כיבוי, הפעלה מחדש והתנתקות דרך `shutdown.exe`, אחרי אישור כפול תוך 3 שניות. אישור פתוח מתבטל כשהבועה נרדמת |
| שמע ועוצמה | Core Audio ב-COM (בלי ספריות חיצוניות). החלפת התקן דרך `IPolicyConfig` (לא מתועד, אבל זה מה ש-Windows עצמו משתמש בו) לכל שלושת התפקידים |
| שומר ער | `SetThreadExecutionState(CONTINUOUS / SYSTEM / DISPLAY)`. מתבטל תמיד בהסרת הבועה או ביציאה |
| פרטיות | זיהוי שימוש מרישומי `CapabilityAccessManager\ConsentStore` (כמו אייקון המיקרופון בשורת המשימות). השתקת מיקרופון דרך Core Audio. חסימת מצלמה דרך הגדרת הפרטיות של המשתמש (`Deny`), גם לתוכנות שולחן עבודה |
| בהירות | WMI למסך מובנה, DDC/CI (`dxva2`) למסכים חיצוניים. רק בחוט רקע, ורק הערך האחרון נשלח (debounce), כי DDC איטי |

כל הגאדג'טים בודקים מצב לכל היותר פעם בשנייה-שלוש, בפעולות זולות, וחלקם רק כשהבועה ערה.

## שאר הגאדג'טים (שלב 4)

| גאדג'ט | איך זה עובד |
|---|---|
| מהירות רשת ופינג | מוני הבתים של כל כרטיסי הרשת הפעילים (`NetworkInterface`), פעם בשנייה. פינג (`Ping`) כל 3 שניות לשרת לבחירה |
| כרטיס מסך וטמפרטורות | עומס: מונה PDH ‏`GPU Engine(*engtype_3D)` לפי כרטיס. טמפרטורת GPU: ‏`D3DKMTQueryAdapterInfo` (מה שמנהל המשימות מציג, WDDM 2.4+). מעבד: אזורי חום ACPI ב-WMI, ברקע כל 6 שניות |
| שטח דיסקים | `DriveInfo` פעם בדקה ובהתעוררות. הבועה מבקשת רוחב לפי מספר הכוננים |
| היסטוריית לוח | `Common/ClipboardWatcher`: בודק רק את `GetClipboardSequenceNumber` פעם בחצי שנייה (טיימר אחד לכל הגאדג'טים). מדלג על תוכן שמסומן `ExcludeClipboardContentFromMonitorProcessing` |
| פומודורו | טיימר לפי שעת סיום (לא נסחף), רץ רק כשהטיימר פעיל |
| פתקית | `TextBox` עם שמירה שנייה אחרי ההקלדה האחרונה, וגם ב-Dispose |
| מדף קבצים | גרירת OLE פנימה (`FileDrop`) והחוצה (`DoDragDrop`). נשמרים רק נתיבים; קבצים שהועברו יורדים מהמדף |
| ניטור שרתים | `http(s)://` נבדק ב-HEAD (תקין מתחת ל-500), כל השאר בפינג. כל דקה, במקביל |
| ממיר יחידות ומטבע | `Utilities/UnitConverter`: אורך, משקל, נפח, מהירות, טמפרטורה ומטבע, בעברית ובאנגלית. שערים מ-open.er-api.com פעם ב-12 שעות, עם מטמון ושערים משוערים כגיבוי |

## הפצה וזיכרון

- **EXE יחיד:** `-p:SingleExe=true` מפעיל `PublishSingleFile`, self-contained, ReadyToRun, בלי PDB/XML. התוספים המובנים נארזים ל-zip שמוטמע כמשאב (`EmbedBuiltInPluginsZip` ב-csproj).
  אין דחיסה בתוך ה-EXE בכוונה: דחיסה הייתה פורסת את הספריות לזיכרון פרטי בכל הפעלה. ה-zip להורדה דוחס אותו.
  **ערפול והצפנה (Obfuscar):** בגרסת ההפצה (`Directory.Build.targets`) שמות המחלקות הפנימיות, המתודות, השדות והמאפיינים במארח ובתוספים המובנים מוחלפים בשמות חסרי משמעות (A, a, B...), והמחרוזות בקוד מוצפנות. נשמרים רק מה שחייב להישאר בשמו: הממשק הציבורי (מחלקות הגאדג'טים שה-manifest מפנה אליהן), מחלקות XAML (App, BubbleWindow), ההגדרות שנשמרות ל-JSON ו-Localization. בנייה בלי ערפול: `-p:NoObfuscate=true`.
  ערפול מקשה מאוד על קריאת הקוד, אבל אינו הגנה מוחלטת: מי שמתעקש יכול עדיין לנתח את ההתנהגות.
- **זיכרון:** GC לא מקבילי עם `System.GC.ConserveMemory=7`; ציור בתוכנה (`RenderMode.SoftwareOnly`, מתג "מצב חיסכון בזיכרון"); `Services/MemoryTrimmer` מנקה את הערימה ומחזיר דפים ל-Windows אחרי ההפעלה, כל 3 דקות ואחרי סגירת לוח הבקרה; לוח הבקרה נבנה מחדש בכל פתיחה.
  גאדג'טי HTML רצים בתהליך WebView2 נפרד (msedgewebview2), שהזיכרון שלו לא נספר ב-Gadgets.exe.

## פיתוח תוספים
המדריך המלא: [PLUGIN_DEV_GUIDE.md](PLUGIN_DEV_GUIDE.md). תבניות: `templates/DotnetGadget/` ו-`templates/WebGadget/`.
