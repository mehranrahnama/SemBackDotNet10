# مرحلهٔ ۹۷ — بررسی قیود چندوالدی NuGet و Restore آفلاین

ورودی این مرحله `Stage96.MissingConstraints.json` است که از فایل دارایی ناقص NuGet استخراج شده بود. برنامهٔ `plan-stage97-constraints.py` قیود هر شناسه را با هم می‌سنجد: نسخهٔ ساده را حداقل فراگیر، `[x]` را نسخهٔ دقیق، و بازه را با مرزهای خودش تفسیر می‌کند. بالاترین حداقل ثبت‌شده فقط در صورت سازگاری با همهٔ قیود به‌عنوان نسخهٔ نامزد دریافت ثبت می‌شود. قیود متعارض، شناور، پیش‌انتشار یا بدون حداقل قابل‌انتخاب برای بررسی دستی علامت‌گذاری می‌شوند. این ابزار نه موجودی نسخه‌ها را حل می‌کند، نه اولویت‌های گراف NuGet را بازسازی می‌کند و نه فایل پروژه یا نسخه‌های آن را تغییر می‌دهد.

برای نمونه، `System.Configuration.ConfigurationManager` دو حداقل `4.5.0` و `9.0.11` دارد؛ نامزد سازگار با هر دو `9.0.11` است. برای `Microsoft.CodeAnalysis.Common` و `Microsoft.CodeAnalysis.Workspaces.Common` قید ثبت‌شده دقیقاً `[5.0.0]` است. هر ۲۰ شناسه نامزد داشتند؛ هفت آزمون مستقل برنامه‌ریز موفق شدند. `Stage97.Plan.json` هم قیدهای اصلی و هم نامزدها را ثبت می‌کند.

## بازتولید

ابتدا کنار ZIP دستور `sha256sum -c SemBackDotNet10-Stage97.zip.sha256` را اجرا کنید. در Bash، از پوشهٔ استخراج بسته و با .NET 10 SDK، Python 3 و `curl`:

```bash
APP="$PWD/SemBackDotNet10"
V="$APP/migration/verification"
FEED=/absolute/path/to/trusted-local-feed
CACHE=/absolute/path/to/reusable-working-nuget-cache
WORK=$(mktemp -d)
# ابتدا ۴۱ بستهٔ منبع مرحلهٔ ۹۶ را در FEED آماده کنید.
python3 "$V/test-stage97-plan.py"
python3 "$V/plan-stage97-constraints.py" "$V/Stage96.MissingConstraints.json" \
  --fetch-input "$WORK/fetch-input.json" > "$WORK/plan.json" || exit 1
python3 "$V/fetch-stage95-missing.py" "$WORK/fetch-input.json" "$FEED" \
  --workers 12 --seconds 18 > "$WORK/fetch.log"
# اگر دریافت کامل نشد، فقط نامزدهای unavailable را از منبع رسمی دوباره بگیرید:
mapfile -t pending < <(python3 -c 'import json,sys; [print(r["id"]+"="+r["selected_version"]) for r in map(json.loads,open(sys.argv[1])) if r["state"]=="unavailable"]' "$WORK/fetch.log")
if ((${#pending[@]})); then
  python3 "$V/fetch-stage96-ranges.py" "$FEED" "${pending[@]}" > "$WORK/retry.log"
fi
cp "$APP/SemBackDotNet10.csproj" "$WORK/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$WORK/NuGet.Config"
(
  cd "$WORK" || exit 2
  rc=0
  timeout -k 5s 175s env MSBuildEnableWorkloadResolver=false \
    DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 dotnet restore SemBackDotNet10.csproj \
    --configfile NuGet.Config --source "$FEED" --packages "$CACHE" \
    -p:NuGetAudit=false --verbosity normal > restore.log 2>&1 || rc=$?
  printf '%s\n' "$rc" > restore.exit
  report_rc=0
  python3 "$V/report-stage94-restore.py" obj/project.assets.json --restore-exit "$rc" > restore-summary.json || report_rc=$?
  test "$report_rc" -le 1 || exit "$report_rc"
  if test -s obj/project.assets.json; then
    python3 "$V/extract-stage97-constraints.py" obj/project.assets.json > missing-constraints.json &&
      python3 "$V/plan-stage97-constraints.py" missing-constraints.json > next-plan.json
  fi
)
```

از کش اختصاصی برای این آزمون استفاده کنید؛ کش مشترک ممکن است بسته‌هایی بیرون از منبع محلی داشته باشد. در این نشست به‌دلیل سقف تعداد فایل‌ها، ورودی‌های کامل کش قبلی با پیوند پوشهٔ نسخه در کش موقت معرفی شدند و استخراج بسته‌های جدید در همان کش موقت انجام شد. فرایند Restore فقط منبع فایل محلی داشت؛ دریافت HTTPS مرحله‌ای جدا بود. ZIP شامل فایل‌های `.nupkg` یا فایل دارایی خام نیست.

## نتیجهٔ Restore

با SDK `10.0.403` هر ۲۰ بسته به منبع اضافه شدند: ۱۶ بسته در دریافت اولیه و ۴ بسته با دریافت قطعه‌ای از NuGet.org. SHA-256 هر ۲۰ فایل با مقدار ثبت‌شده در لاگ دریافت تطبیق داده شد؛ چهار دریافت قطعه‌ای علاوه بر آن با SHA-512 اعلام‌شدهٔ منبع تطبیق داده شدند. این بررسی جایگزین اعتبارسنجی مستقل امضا یا ممیزی امنیتی نیست.

Restore با ۶۱ بستهٔ محلی و کد خروج `1` پایان یافت. فایل دارایی تازه (نسخهٔ ۴) شامل ۶۷ ورودی بسته بود. هیچ‌یک از ۲۰ شناسهٔ قبلی دوباره در خطاها دیده نشد، اما ۱۳ خطای `NU1101` برای شناسه‌های تازه و یک `NU1102` ثبت شد. برای `System.Security.Cryptography.ProtectedData`، نسخهٔ `6.0.0` موجود بود؛ `MiNET` حداقل `6.0.0` و `System.Configuration.ConfigurationManager` حداقل `9.0.11` می‌خواهند. پس `9.0.11` نامزد دریافت است، نه نسخه‌ای که این مرحله resolve کرده باشد. هشدار `NU1603` برای `Microsoft.TestPlatform.ObjectModel` همچنان ثبت شد (`17.14.1` به‌جای حداقلِ پیدا‌نشدهٔ `17.0.0`).

`Stage97.MissingConstraints.json` هر ۱۴ خطا را با قیدهای والدها پوشش می‌دهد و `Stage97.NextPlan.json` نامزدهای دریافت را ثبت می‌کند. هیچ‌یک از این ۱۴ شناسه قید مستقیم ثبت‌شده در پروژهٔ این آزمون نداشت. این نامزدها هنوز دریافت نشده‌اند. Build و پروب MVC واقعی تا موفق شدن Restore اجرا نشدند. در بسته، لاگ‌های `Stage97.*` و گزارش‌های JSON در `SemBackDotNet10/migration/verification/` قرار دارند.

کد اجرایی، EF و SQL تغییر نکردند؛ میزبان و SQL Server اجرا نشدند و `db.sql` اجرا یا import نشد. بررسی آفلاین، رفع ۴۰۴ محیط مستقر، مجوز یا جداسازی مستأجر را تأیید نمی‌کند.
