# مرحلهٔ ۹۳ — تکمیل منبع محلی بسته‌های مستقیم

فایل پروژه و نسخه‌ها عوض نشده‌اند. با انتقال ۸ بستهٔ تأییدشدهٔ مرحلهٔ ۹۲ و دریافت ۴ بستهٔ باقی‌مانده از NuGet رسمی، ممیزی ساختاری منبع محلی به **۱۲ از ۱۲** رسید. بسته‌های باقی‌مانده `Microsoft.EntityFrameworkCore`، `Elastic.Clients.Elasticsearch`، `MiNET` و `System.Linq.Dynamic.Core` بودند. شناسه و نسخه از `nuspec` خوانده شد، ساختار و CRC فایل ZIP کنترل شد و اثرانگشت SHA-256 هر بسته در `Stage93.LocalFeed.log` ثبت شده است. این ممیزی بررسی امضا یا کامل‌بودن بسته‌های گذرا نیست. فایل‌های `.nupkg` در ZIP مرحله گنجانده نشده‌اند. در این نشست منبع ۱۲ بسته‌ای در `/mnt/data/stage93-work/local-feed` است؛ در محیط دیگر مسیر منبع خود را بدهید.

## آنچه Restore نشان داد

- `Stage93.OfflineRestore.log`: آزمون روی کپی فایل پروژه و منبع موقت ۱۱ بسته‌ای، بدون خروجی قابل استفاده، با کد ۱۲۴ متوقف شد.
- `Stage93.StaticGraphRestore.log`: آزمون دوباره روی کپی فایل پروژه و منبع ۱۲ بسته‌ای، با ارزیابی گراف ایستا و گزارش عادی؛ ارزیابی یک پروژه تکمیل شد، اما سقف ۴۴ ثانیه پیش از تولید `project.assets.json` رسید و کد ۱۲۴ ثبت شد. گزارش قطعی از کمبود بسته‌های گذرا به دست نیامد.
- `Stage93.PackageFetch.log` و `Stage93.Elastic.log`: نتیجهٔ دریافت بسته‌ها. اندازهٔ پاسخ یا `HTTP 200` به‌تنهایی موفقیت دانلود نیست؛ ورودی فقط پس از دانلود کامل و بررسی آرشیو نگه داشته شد.

## بازتولید

ابتدا `sha256sum -c SemBackDotNet10-Stage93.zip.sha256` را از کنار فایل ZIP اجرا کنید. پس از استخراج، با منبع محلی مورداعتماد:

```bash
APP=SemBackDotNet10
V="$APP/migration/verification"
FEED=/absolute/path/to/trusted-local-feed
python3 "$V/audit-stage92-local-feed.py" "$APP/SemBackDotNet10.csproj" "$FEED" \
  > stage93-direct-inventory.json
```

برای تکرار Restore تشخیصی فقط از روی فایل پروژه، بدون دست‌زدن به سورس و بدون شروع میزبان (Bash/Linux):

```bash
set -o pipefail
FEED=/absolute/path/to/trusted-local-feed
WORK=$(mktemp -d)
cp SemBackDotNet10/SemBackDotNet10.csproj "$WORK/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$WORK/NuGet.Config"
(
  cd "$WORK" && timeout -k 4s 44s env MSBuildEnableWorkloadResolver=false \
    DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 dotnet restore SemBackDotNet10.csproj \
    --configfile NuGet.Config --source "$FEED" --packages "$WORK/packages" \
    --disable-parallel -p:RestoreUseStaticGraphEvaluation=true -p:NuGetAudit=false \
    --verbosity normal
) 2>&1 | tee stage93-restore-reproduction.log
```

در اجرای بعدی، برای گرفتن خروجی رفع وابستگی مهلت کافی در نظر بگیرید. پس از Restore موفق از منبع کامل (مستقیم و گذرا)، `run-stage91-mvc-probe.py --nuget-source "$FEED"` را اجرا کنید. هیچ Build از SemBack یا پروب اسمبلی واقعی در این مرحله انجام نشد؛ هیچ میزبان شروع نشد و هیچ اتصال به SQL Server صورت نگرفت. `db.sql` اجرا یا import نشد؛ نتیجه‌ای دربارهٔ ۴۰۴ مستقر به دست نیامد.
