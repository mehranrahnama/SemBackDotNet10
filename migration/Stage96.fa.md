# مرحلهٔ ۹۶ — دریافت سه بستهٔ بزرگ و بررسی وابستگی‌های گذرا

استخراج کامل ZIP در آغاز به سقف تعداد فایل‌های سامانه (inode) رسید؛ فقط استخراج ناقص این مرحله حذف شد. برای Restore فقط کپی فایل `.csproj` و تنظیمات NuGet در پوشهٔ موقت قرار گرفت. کد پروژه و فایل‌های مرحلهٔ قبل دست‌نخورده ماندند؛ تلاش‌های Restore از کش کاری استخراج‌شدهٔ مرحلهٔ ۹۵ مجدداً استفاده کردند.

`fetch-stage96-ranges.py` از flat-container رسمی NuGet.org با قطعه‌های ۵۱۲ کیلوبایتی دریافت می‌کند. ابزار `206`، بازه و اندازهٔ دقیق، ثبات ETag و SHA-512 میان پاسخ‌ها و SHA-512 فایل بازسازی‌شده را بررسی می‌کند. پیش از انتشار فایل، بررسی ZIP/CRC و شناسه/نسخهٔ `.nuspec` و ثبت SHA-256 انجام می‌شود. فایل ناقص یا نامنطبق منتشر نمی‌شود. این کنترل‌ها جای اعتبارسنجی مستقل امضا، ممیزی امنیتی یا تأیید ناشر را نمی‌گیرند.

## بازتولید

ابتدا کنار ZIP دستور `sha256sum -c SemBackDotNet10-Stage96.zip.sha256` را اجرا کنید. سپس در Bash، از پوشهٔ استخراج بسته و با .NET 10 SDK، Python 3 و `curl`:

```bash
APP="$PWD/SemBackDotNet10"
V="$APP/migration/verification"
FEED=/absolute/path/to/trusted-local-feed
CACHE=/absolute/path/to/reusable-working-nuget-cache
mkdir -p "$FEED" "$CACHE"
# ابتدا ۳۸ بستهٔ معتبر مرحلهٔ ۹۵ را طبق راهنمای آن مرحله در FEED آماده کنید.
python3 "$V/test-stage96.py"
python3 "$V/fetch-stage96-ranges.py" "$FEED" \
  DocumentFormat.OpenXml=3.1.1 Microsoft.CodeAnalysis.CSharp=5.0.0 Microsoft.Data.SqlClient=6.1.7
python3 "$V/inventory-stage96-nuspec.py" "$FEED" "$V/Stage95.ObservedRestoreErrors.json"
WORK=$(mktemp -d)
cp "$APP/SemBackDotNet10.csproj" "$WORK/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$WORK/NuGet.Config"
(
  cd "$WORK" || exit 2
  rc=0
  timeout -k 5s 160s env MSBuildEnableWorkloadResolver=false \
    DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 dotnet restore SemBackDotNet10.csproj \
    --configfile NuGet.Config --source "$FEED" --packages "$CACHE" \
    -p:NuGetAudit=false --verbosity normal > restore.log 2>&1 || rc=$?
  printf '%s\n' "$rc" > restore.exit
  python3 "$V/report-stage94-restore.py" obj/project.assets.json --restore-exit "$rc" > restore-summary.json
  test ! -s obj/project.assets.json || python3 "$V/extract-stage96-constraints.py" obj/project.assets.json > missing-constraints.json
)
```

کش باید در اختیار همین آزمون باشد؛ کش پر ممکن است بسته‌هایی بیرون از منبع محلی داشته باشد. برای آزمون مستقل منبع از کش خالی استفاده کنید و مهلت را متناسب با استخراج بسته‌ها افزایش دهید. این مرحله فایل‌های `.nupkg` را در ZIP بازتوزیع نمی‌کند.

## نتیجه

هفت آزمون آفلاین موفق شدند. هر سه دانلود رسمی این مرحله کامل شدند و منبع محلی به ۴۱ بسته رسید (`Stage96.RangeFetch.log`). ممیزی `.nuspec` برای همهٔ ۱۲ شناسهٔ جدیدِ ثبت‌شده در مرحلهٔ ۹۵ حداقل یک اظهار وابستگی یافت (`Stage96.NuspecCandidates.json`). گروه‌های هدف عیناً ذخیره شدند؛ خروجی ممیزی به‌تنهایی گروه منتخب NuGet، حل گراف یا نسخهٔ انتخابی را تعیین نمی‌کند. برای مثال، `System.Configuration.ConfigurationManager` در گروه‌ها و بسته‌های مختلف چند قید متفاوت دارد.

تلاش اول، پیش از تکمیل سه دانلود، با کد ۱۲۴ پایان یافت و فایل دارایی نساخت (`Stage96.BeforeRestore.log`). تلاش دوم با هر ۴۱ بسته، فایل دارایی نسخهٔ ۴ را نوشت و با کد ۱ پایان یافت (`Stage96.AfterRestore.log`). سه شناسهٔ تأمین‌شده دیگر `NU1101` نداشتند؛ ۲۰ شناسه غایب گزارش شد: ۱۲ شناسهٔ دیده‌شده در مرحلهٔ ۹۵ و ۸ شناسهٔ تازه. هشدار برآورد نسخهٔ `NU1603` برای `Microsoft.TestPlatform.ObjectModel` همچنان باقی بود (`Stage96.RestoreSummary.json`).

`Stage96.MissingConstraints.json` برای هر ۲۰ شناسه، بسته‌های درخواست‌کننده و قیود دقیق را از هدف `net10.0` در فایل دارایی ناقص ثبت می‌کند. پنج شناسه چند والد دارند. گام بعد، بررسی همهٔ قیود هر بسته، تأمین نسخه‌های سازگار از منبع مورداعتماد و تکرار Restore است. ابزار دریافت Stage 95 فقط یک والد در هر ردیف را می‌پذیرد؛ گزارش جدید را بدون بررسی به آن ندهید. فایل دارایی خام در ZIP نیست.

هیچ تغییر اجرایی در SemBack، EF یا SQL انجام نشد؛ Build، اجرای میزبان، پروب MVC و اتصال SQL Server تا اینجا انجام نشدند. `db.sql` اجرا یا import نشد و علت ۴۰۴ محیط مستقر از این آزمون نتیجه‌گیری نمی‌شود.
