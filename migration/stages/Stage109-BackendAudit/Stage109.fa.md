# Stage109 — ممیزی بک‌اند و تطبیق مسیرهای شناخته‌شده

## نتیجه

Stage108 از نظر Build موفق است، اما مهاجرت APIها کامل نیست. این مرحله فقط شواهد و ابزار ممیزی اضافه می‌کند؛ کد اجرایی Stage108، EF، SQL و `db.sql` تغییر نکرده‌اند. هیچ گردش کاری یا درخواست تغییر داده اجرا نشد. فرانت، قرارداد آن و محیط مستقر در اختیار ممیزی نبودند؛ درصد پوشش واقعی فرانت قابل محاسبه نیست.

## روش و نتایج

- SHA-256 آرشیو Stage108 تأیید شد؛ ۱۱۴۷ فایل C# و پروژهٔ اصلی در آرشیو با درخت سورس بررسی‌شده تطبیق داده شد. Build Release ثبت‌شدهٔ Stage108: صفر خطا، ۵۶۵ هشدار، با تحلیل‌گرهای خاموش.
- اسمبلی Release واقعی روی Kestrel محلی با تنظیمات ساختگی، `PathBase=/sem` و بدون تعویق اعتبارسنجی DI بالا آمد. مسیرها از `EndpointDataSource` میزبان استخراج شدند: ۳۶۷ ردیف endpoint MVC، از جمله ۳۵۲ ردیف با پیشوند `api/v1/`؛ جدا از `/health` و مسیر توسعهٔ OpenAPI. این شمارش مسیرهای قابل تطبیق است، نه قابلیت‌های کامل. کلید تکراری یکسان از نظر متن مسیر (بدون حساسیت به حروف)، HTTP method و ترتیب یافت نشد؛ این آزمون هم‌پوشانی معنایی تمام route constraintها را اثبات نمی‌کند.
- هر ۹۱ نوع کنترلر دارای مسیر با `IControllerFactory` در Scope مستقل ساخته شد. ۸۱ مورد ساخته شدند. ۱۰ مورد وابستگی حل‌نشده داشتند و ۴۷ ردیف endpoint به آن‌ها تعلق دارند. آزمون سازنده به‌معنی موفقیت اکشن، پارامتر `[FromServices]`، فیلترها یا زیرساخت نیست. اتصال SQL با مقصد ساختگی loopback به پورت ۱ تنظیم شد؛ هیچ SQL Server واقعی هدف قرار نگرفت. درخواست اولیه OpenAPI به علت عبور از زنجیرهٔ عمومی میان‌افزارها پاسخی در مهلت آزمون نداد و تکرار نشد؛ فایل قرارداد OpenAPI معتبر از آن استخراج نشد.
- در اجرای نهایی، CORS با Origin ساختگی برای preflight مسیر ورود و حتی برای مسیر ناموجود `204` داد. بنابراین `OPTIONS 204` نشانهٔ ثبت یا سلامت `POST` نیست. موجودی مسیر از خود MVC گرفته شده است، نه از نتیجهٔ preflight.
- اسکن محافظه‌کارانهٔ سورس، ۶۶ فایل با الگوی صریح `throw new NotImplementedException` پیدا کرد: ۳۸ فایل شاخص، ۲۰ اقدام، ۸ ارزیابی. با تطبیق نشانگرهای مستقیم یا 501 صریح با endpointهای ثبت‌شده، ۲۰ متد و ۲۱ ردیف مسیر مشخص شدند. این حداقل است؛ الگوی متنی جایگزین call graph نیست و متدهای استاب در لایهٔ سرویس، خروجی خالی ساختگی یا ناسازگاری رفتار کسب‌وکار ممکن است خارج از شمارش بمانند. ۲۱ و ۴۷ با هم هم‌پوشانی دارند و قابل جمع‌زدن نیستند.
- در نمونهٔ ۳۲ فراخوانی انتخاب‌شده از گزارش‌های قبلی و مسیرهای 501 صریح: ۲۳ مورد فقط تطبیق مسیر و verb دارند، ۶ مورد route غایب‌اند و ۳ مورد ثبت‌شده اما صراحتاً ناقص‌اند. این نمونه نمایندهٔ کل فرانت نیست.

## یافته‌های اولویت‌دار

**مسیرهای غایب:** `PUT measureActPlan/daily-value` (متد `editDailyValues` در `measureDomain/controller/MeasureActPlanController.cs:114–118` عمومی نیست و پیاده‌سازی ندارد)؛ `POST evaluationMeasure/page`، `POST evaluationAction/page` و `POST evaluationTeamHeader/findAllMasterRater` (بخش‌های متناظر کنترلرها در `evaluationDomain/controller` فقط یادداشت مهاجرت‌اند)؛ `POST switch_user` (فیلتر در سورس وجود دارد اما در pipeline ثبت نشده؛ نباید بدون قرارداد مجوز و حسابرسی فعال شود)؛ `PUT controlpanel` (کنترلر فقط دو مسیر POST صفحه‌بندی دارد). همه نسبت به `/sem/api/v1` هستند.

**مسیرهای حاضر ولی ناقص:** `POST user/create`، `POST organization` و `GET measureCatalog/insertHamsooMeasure`، پاسخ 501 در بدنهٔ اکشن دارند. خانوادهٔ `actionActPlan` نمونهٔ مسیرهایی است که بعضی اکشن‌های میانی‌شان بدنهٔ `NotImplementedException` دارند و سازندهٔ کنترلر قدیمی هم `IActionActPlanService` حل‌نشده دارد؛ بعضی از آن مسیرها مستقیماً در ریشه ثبت شده‌اند، نه زیر `api/v1`. `POST api/v1/actionActPlan/page/progress` به کنترلر دیگری وصل است و نباید با این خانواده یکی فرض شود.

**وابستگی‌های حل‌نشده:** CartableRoyalVision، Comment، Report، StimulsoftReport، Ticket، Log، ActionActPlan، CamundaIntegration، Poopak و SystemConfiguration. `results/HostInventory.json` نام دقیق type مورد نیاز و endpointهای هر کنترلر را دارد. این یافته برای پروفایل ساختگی آزمون است؛ تعریف adapter، پیکربندی محیط و قرارداد B2B هر قابلیت جداگانه باید بررسی شوند.

**ورود و استقرار:** Route ورود در میزبان ثبت شده است، ولی ثبت route معادل `200` یا رفع `404` روی پراکسی نیست. اگر `503` همراه `AUTHENTICATION_NOT_CONFIGURED` از خود کنترلر صادر شود، صدور JWT محلی برای ورود فعال نیست. برای تشخیص 404 واقعی، وضعیت و کد پالایش‌شدهٔ همان انتشار، `PathBase`، مسیر پراکسی و نام endpoint انتخاب‌شده لازم است؛ بدون بدنهٔ درخواست، حساب کاربری، رمز و توکن.

## تکمیل تطابق فرانت

سورس ماژول API فرانت یا قرارداد فراخوانی‌ها را بگیرید. برای مرحلهٔ مقایسهٔ اولیه، `known-calls.json` قالب نمونه است: `method` و `path` بدون query، شناسهٔ واقعی یا توکن؛ برای پارامتر مسیر از `{name}` استفاده شود. اسکریپت `compare-routes.py` فقط شکل مسیر و verb را بررسی می‌کند و عمداً نام و constraint پارامتر را در مرحلهٔ تطبیق اولیه نادیده می‌گیرد. برای پذیرش هر جریان باید بدنهٔ ورودی، فیلترها و صفحه‌بندی، کلیدها و نوع‌های پاسخ، کدهای وضعیت، مجوزها و جداسازی مستأجر در محیط تست بررسی شوند. تست SQL Server/LDAP/Keycloak، عملیات نوشتن، صحت داده و قرارداد HTTP سرتاسری خارج از پوشش فعلی‌اند.

## بازتولید

در مسیر `SemBackDotNet10`، Build پروژهٔ اصلی را طبق `migration/stages/Stage108-Authentication/Stage108.fa.md` انجام دهید. سپس از ریشهٔ `SemBackDotNet10`:

```bash
A=migration/stages/Stage109-BackendAudit
DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build "$A/Stage109Hook.csproj" -c Release -p:NuGetAudit=false
OUT=$(mktemp -d)
python3 "$A/run-host.py" bin/Release/net10.0/SemBackDotNet10.dll "$A/bin/Release/net10.0/Stage109Hook.dll" "$OUT"
python3 "$A/scan-markers.py" . "$OUT/HostInventory.json" "$OUT/Markers.json"
python3 "$A/compare-routes.py" "$OUT/HostInventory.json" "$OUT/Markers.json" "$A/known-calls.json" "$OUT/KnownCalls.json"
```

مسیر اسمبلی را اگر Build در مسیر دیگری خروجی داد، جایگزین کنید. از ماشین یا کانتینر ایزوله استفاده کنید؛ فقط دادهٔ ساختگی. ابزار هیچ درخواست کاربردی، مهاجرت یا تست نوشتن اجرا نمی‌کند. برای بازسازی آرشیو روی سیستم محلی، با داشتن ZIP و checksum مرحلهٔ ۱۰۸، اجرا کنید:

```bash
python3 "$A/pack-stage109.py" /path/SemBackDotNet10-Stage108-IntegratedSource.zip "$A" /path/SemBackDotNet10-Stage109-IntegratedSource.zip
```

`results/HostChecks.json` حدود آزمون HTTP محلی را ثبت می‌کند. `db.sql` فقط مرجع متنی است و در آرشیو یا مراحل اجرا نیست.
