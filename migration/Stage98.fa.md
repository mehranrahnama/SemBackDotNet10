# مرحلهٔ ۹۸ — Restore آفلاین و بررسی آمادگی Build

ورودی این مرحله `Stage97.MissingConstraints.json` از فایل دارایی ناقص مرحلهٔ قبل بود. هر ۱۴ نامزد اولیه به منبع اضافه شدند و تعداد بسته‌های محلی از ۶۱ به ۷۵ رسید. برای `System.Security.Cryptography.ProtectedData` نسخهٔ `9.0.11` اضافه شد، بدون تغییر نسخه‌های `.csproj`. بستهٔ حدود ۲۰٫۸ مگابایتی `Microsoft.Identity.Client.NativeInterop 0.20.6` پس از ناقص ماندن دریافت یک‌تکه، در ۴۰ قطعه از NuGet.org دریافت شد؛ SHA-512 نهایی با متادیتای منبع تطبیق داشت. SHA-256 هر ۱۴ فایل نیز با لاگ دریافت تطبیق داده شد. این بررسی ممیزی امنیتی یا اعتبارسنجی مستقل امضا نیست.

اولین Restore با `NU5037` و بدون فایل دارایی پایان یافت: ورودی `ExcelNumberFormat` در کش قدیمی فایل `nuspec` نداشت. ۹ پیوند ناقص فقط از کش موقت همین مرحله حذف شدند، نه از کش‌ها یا آرشیوهای قبلی. منبع محلی و نسخه‌های اعلامی تغییر نکردند؛ NuGet امکان استخراج مجدد از آرشیو محلی را یافت. جزئیات در `Stage98.CacheRepair.log` است. وجود `.nupkg.metadata` به‌تنهایی برای تشخیص یک ورودی کامل کافی نیست.

## بازتولید

ابتدا کنار بسته دستور `sha256sum -c SemBackDotNet10-Stage98.zip.sha256` را اجرا کنید. بسته‌ها بازتوزیع نشده‌اند؛ با منبع فایل محلی مرحلهٔ ۹۷ و یک کش خالیِ اختصاصی آغاز کنید، نه کش عمومی یا یک نمونهٔ ناقص از آن. ابزار دریافت صرفاً در گام جداگانه به منابع HTTPS شناخته‌شده دسترسی می‌گیرد؛ `dotnet restore` تنها منبع فایل محلی دارد. `NuGetAudit=false` فقط برای جداسازی Restore آفلاین است؛ گزارش امنیت وابستگی‌ها محسوب نمی‌شود.

با Bash، Python 3، curl و SDK دات‌نت ۱۰، از پوشهٔ استخراج بسته:

```bash
APP="$PWD/SemBackDotNet10"
V="$APP/migration/verification"
FEED=/absolute/path/to/trusted-local-feed
WORK=$(mktemp -d)
REPORTS=$(mktemp -d)
cp "$APP/SemBackDotNet10.csproj" "$WORK/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$WORK/NuGet.Config"
bash "$V/run-stage98-round.sh" "$V" "$V/Stage97.MissingConstraints.json" \
  "$FEED" "$WORK" "$REPORTS" stage98-first
```

این اسکریپت هر بار فایل دارایی قبلی همان پوشهٔ آزمایش را کنار می‌گذارد و کد خروج، گزارش Restore و در صورت وجود فایل دارایی تازه، قیدهای بسته‌های مشکل‌دار را ذخیره می‌کند. اگر قیدهای جدید ثبت شدند، در دور بعد همان فایل `*.MissingConstraints.json` را ورودی کنید و برای خروجی پیشوندی تازه بگذارید. کد خروج ناموفق با وجود فایل دارایی، مجوز Build نیست.

فقط پس از Restore موفق، پروب جداگانه را اجرا کنید (متغیر `ZIP` باید مسیر مطلق همین بسته باشد):

```bash
BUILDROOT=$(mktemp -d)
STAGE98_SKIP_ANALYZERS=1 bash "$V/run-stage98-mvc.sh" "$ZIP" "$FEED" "$WORK/packages" "$BUILDROOT" "$REPORTS"
python3 "$V/check-stage98-routes.py" "$REPORTS/Stage98.Mvc.json" > "$REPORTS/Stage98.RouteCheck.json"
```

پروب از `Stage91MvcProbe.cs.txt` استفاده می‌کند و فایل‌های SQL و تنظیمات محیط را به پوشهٔ کامپایل نمی‌برد. پس از Restore آفلاین پروژهٔ پروب، Build با `--no-restore` انجام می‌شود. پروب نقطهٔ ورود SemBack را اجرا نمی‌کند، اکشن‌ها را صدا نمی‌زند و هیچ سرویس HTTP را شروع نمی‌کند. متادیتای حاصل، کشف پیش‌فرض MVC برای اسمبلی محلی است؛ رفتار PathBase، پراکسی، مجوز یا جداسازی مستأجر در محیط مستقر را اثبات نمی‌کند.

## نتیجهٔ نهایی

Restore پس از ترمیم کش یک `NU1101` گزارش کرد: `NETStandard.Library 2.0.0` حداقل `Microsoft.NETCore.Platforms 1.1.0` را می‌خواست. پس از دریافت این بسته، دور C با ۷۶ آرشیو محلی، ۸۲ ورودی بسته در فایل دارایی و کد خروج `0` پایان یافت. هشدار `NU1603` برای `Microsoft.TestPlatform.ObjectModel` باقی ماند؛ `MiNET` حداقل `17.0.0` را می‌خواست ولی منبع محلی `17.14.1` را resolve کرد. در Restore پروژهٔ پروب علاوه بر آن، نسخهٔ `Newtonsoft.Json 13.0.3` به‌جای حداقلِ پیدا‌نشدهٔ `13.0.1` گزارش شد. این هشدارها به معنی تأیید سازگاری زمان اجرا نیستند.

اولین Build در مهلت ۱۷۰ ثانیه با کد `124` متوقف شد. تلاش بعدی از همان Restore موفق، با مهلت بیشتر و `RunAnalyzers=false` انجام شد و به دو `CS0234` در `Program.cs` رسید. علت در کپی آزمایشی بود: ابزار فایل‌های `FlywayRunner.cs` و `SupremeBackfillService.cs` را به‌خاطر قرار داشتن در پوشهٔ `migration` حذف کرده بود. ابزار اصلاح شد تا همهٔ فایل‌های C# پروژه، از جمله این دو، را کپی کند و همچنان SQL و تنظیمات محیط را منتقل نکند. `Stage98.Validation.log` تطابق فایل‌های C# و پروژهٔ کپی اصلاح‌شده با ZIP قبلی را ثبت می‌کند. کد اجرایی، EF و SQL تغییری نکردند؛ `db.sql` اجرا یا وارد نشد.

Build اصلاح‌شده در حالت Release و با `RunAnalyzers=false` موفق شد: ۰ خطا و ۵۶۸ هشدار در جمع‌بندی Build. پروب با کد خروج `0` تعداد ۳۷۰ توصیف‌گر MVC را از اسمبلی واقعی SemBack خواند. بررسی پنج زوج فعل/قالب منتخب مرحلهٔ ۸۹ هم موفق بود: هر زوج دقیقاً یک توصیف‌گر منطبق داشت. فهرست کامل در `verification/Stage98.Fixed/Stage98.Mvc.json` و تطبیق در `verification/Stage98.Fixed/Stage98.RouteCheck.json` است. `Stage98.LocalAssembly.sha256` هش اسمبلی محلی برای ثبت شواهد است؛ اختلاف احتمالی با باینری مستقر به‌تنهایی علت ۴۰۴ را ثابت نمی‌کند.

گام بعدی برای ۴۰۴: از اپراتور همان استقرار مجاز، نسخه/هش باینری، `Application:PathBase` و مسیر ورودی و بازنویسی‌شدهٔ پراکسی را بدون توکن، کوکی یا اطلاعات اتصال بگیرید. سپس همان فعل و مسیر را با متادیتای همان محیط مقایسه کنید. متادیتای این مرحله را به‌جای شواهد محیط مستقر وارد ابزار مرحلهٔ ۹۰ نکنید.
