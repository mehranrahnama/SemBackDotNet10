# مرحلهٔ ۹۴ — ثبت نتیجهٔ Restore آفلاین

این مرحله فقط کپی فایل پروژه را با ۱۲ بستهٔ مستقیم مرحلهٔ ۹۳ Restore کرد. منبع NuGet عمومی در تنظیمات Restore فعال نبود. نسخه‌ها، کد برنامه و SQL تغییر نکردند. هیچ میزبان SemBack شروع نشد، هیچ اتصال SQL Server انجام نشد و `db.sql` نه اجرا شد و نه import.

## بازتولید

ابتدا کنار ZIP دستور `sha256sum -c SemBackDotNet10-Stage94.zip.sha256` را اجرا کنید. سپس از پوشه‌ای که ZIP در آن استخراج شده، با منبع محلی مورداعتماد، در Bash:

```bash
APP="$PWD/SemBackDotNet10"
FEED=/absolute/path/to/trusted-local-feed
WORK=$(mktemp -d)
cp "$APP/SemBackDotNet10.csproj" "$WORK/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$WORK/NuGet.Config"
(
  cd "$WORK" || exit 2
  rc=0
  timeout -k 5s 130s env MSBuildEnableWorkloadResolver=false \
    DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 dotnet restore SemBackDotNet10.csproj \
    --configfile NuGet.Config --source "$FEED" --packages "$WORK/packages" \
    --disable-parallel -p:RestoreUseStaticGraphEvaluation=true -p:NuGetAudit=false \
    --verbosity normal > restore.log 2>&1 || rc=$?
  printf '%s\n' "$rc" > restore.exit
  python3 "$APP/migration/verification/report-stage94-restore.py" \
    obj/project.assets.json --restore-exit "$rc" > restore-summary.json
)
```

گزارش‌ساز فقط فایل تازهٔ اجرای جاری و کد خروج همان اجرا را باید بخواند. در تکرار با کش موجود، اول فایل‌های `obj` متعلق به اجرای قبلی را جدا کنید. `NU1101` به معنی نیافتن شناسه در منابع همان اجراست؛ کدهای مربوط به نسخه یا تعارض جدا گزارش می‌شوند. اگر لاگ ساختاریافته شناسه‌ای ندهد، ابزار آن را از متن پیام حدس نمی‌زند. `resolved-net10.0` نیازمند کد خروج صفر، نبود خطا در فایل و گراف پکیج `net10.0` است؛ این وضعیت Build یا موفقیت میزبان را ثابت نمی‌کند. حالت بدون فایل و فرمت نامعتبر هم قابل‌تفکیک‌اند. Audit در این آزمون آفلاین غیرفعال بود؛ این اجرا جای بررسی امنیت بسته‌ها را نمی‌گیرد.

## نتیجهٔ این نشست

در تلاش اول با کش خالی، NuGet ۹ بسته را ثبت کرد و با کد ۱۲۴ پیش از ساخت فایل دارایی متوقف شد (`Stage94.FirstRestore.log`). تکرار با همان کش، فایل دارایی نسخهٔ ۴ را ساخت، اما با کد ۱ خارج شد و برای ۲۹ شناسهٔ متمایز خطای `NU1101` گزارش کرد (`Stage94.ResumeRestore.log`). در همان گراف هشدار `NU1603` برای `Microsoft.TestPlatform.ObjectModel` ثبت شد: نسخهٔ حداقل 17.0.0 پیدا نشد و در گراف ناقص 17.14.1 دیده شد. این انتخاب گزارش شده است و فایل پروژه تغییر نکرده است. شش آزمون مستقل گزارش‌ساز موفق بودند (`Stage94.Report.Tests.log`).

`Stage94.RestoreSummary.json` خلاصهٔ ساختاریافتهٔ خروجی است. `Stage94.MissingConstraints.json` برای همهٔ ۲۹ شناسه، بستهٔ درخواست‌کننده و مقدار قید نسخه را از `targets.net10.0.<package>.dependencies` در فایل دارایی ناقص ثبت می‌کند. قید گزارش‌شده را نسخهٔ قفل‌شده یا پیشنهاد ارتقا تلقی نکنید؛ با اضافه‌شدن این بسته‌ها ممکن است وابستگی‌های بیشتری ظاهر شوند. آرشیو شامل فایل خام دارایی و خود بسته‌های NuGet نیست.

گام بعدی، تکمیل منبع بر اساس شناسه‌ها و قیود مشاهده‌شده و اجرای دوبارهٔ Restore است. تا زمانی که Restore کامل موفق نشده، Build و پروب MVC مرحلهٔ ۹۱ اجرا نشده‌اند و علت ۴۰۴ محیط مستقر همچنان نیازمند شواهد همان محیط است.
