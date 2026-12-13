# مرحلهٔ ۱۰۲ — Build انتشار با تحلیل‌گرها و نگه‌داری آخرین سورس

سورس این مرحله، بستهٔ تأییدشدهٔ مرحلهٔ ۱۰۱ است. Build پروژهٔ اصلی و پروب MVC با SDK `10.0.403`، پیکربندی `Release` و `--no-restore` پس از Restore مستقل و بدون fallback انجام شد. تحلیل‌گرها با `RunAnalyzers`، `RunAnalyzersDuringBuild` و `EnableNETAnalyzers` فعال شدند. در Build پروب، `CopyLocalLockFileAssemblies=false` صرفاً برای جلوگیری از کپی حجیم وابستگی‌ها در خروجی تنظیم شد؛ این خروجی برای Publish یا اجرا نیست. پروب و میزبان اجرا نشدند، SQL Server استفاده نشد و `db.sql` اجرا یا وارد نشد. کد برنامه، EF و SQL تغییری نکرده‌اند.

نتیجهٔ هر Build در `Stage102.BuildAudit.json` و `Stage102.probe.BuildAudit.json` آمده است. این گزارش‌ها شمارش هشدار و خطا را با خلاصهٔ MSBuild و کد خروج تطبیق می‌دهند. هشدارهای `NU1603` به انتخاب نسخهٔ جایگزین وابستگی‌های MiNET مربوط‌اند؛ Build موفق این هشدارها را رفع نمی‌کند.

## نگه‌داری فایل‌ها

- تنها جدیدترین بستهٔ کامل سورس و فایل SHA-256 آن نگه داشته شود. لاگ، دستور بازتولید و ابزارهای مورد نیاز داخل همان ZIP هستند.
- در هر مرحله، پیش از حذف بستهٔ قبلی، تطابق SHA-256، سلامت ZIP، و حفظ محتوای سورس و مدارک قبلی در بستهٔ جدید بررسی شود. بعد از بررسی، کش و پوشه‌های کاری قابل بازتولید حذف و حجم فضای کار اندازه‌گیری شود. معیار سقف پروژه در این مرحله کمتر از `1,000,000,000` بایت است.
- `db.sql` ورودی مستقل برای ارجاع متنی است و در ZIP قرار نگرفته؛ بدون تأیید DBA اجرا یا import نشود. بسته حاوی `.nupkg` یا باینری ساخته‌شده نیست. قالب و ابزار بررسی شواهد ۴۰۴ مرحلهٔ ۹۹ در همین بسته باقی‌اند.

## بازتولید

ابتدا کنار فایل ZIP دستور `sha256sum -c SemBackDotNet10-Stage102.zip.sha256` را اجرا کنید و بسته را در پوشه‌ای جدا استخراج کنید. Python 3.11 یا جدیدتر، Bash، curl و SDK دات‌نت ۱۰ لازم‌اند. متغیر `ZIP` مسیر مطلق بسته و `V` مسیر `SemBackDotNet10/migration/verification` در پوشهٔ استخراج‌شده است. برای کش NuGet و خروجی Build فضای موقت کافی در نظر بگیرید. دانلود منبع و Restore آفلاین دو گام جدا هستند.

```bash
WORK=$(mktemp -d)
mkdir "$WORK/app" "$WORK/reports"
python3 "$V/stage102-feed.py" fetch "$WORK/feed" \
  --manifest "$V/Stage102.FeedManifest.json"
STAGE101_CACHE="$WORK/cache" STAGE101_RESTORE_TIMEOUT=600 \
  bash "$V/run-stage101.sh" "$ZIP" "$WORK/feed" "$WORK/app" "$WORK/reports" app
STAGE102_BUILD_TIMEOUT=900 \
  bash "$V/run-stage102-build.sh" "$ZIP" "$WORK/app" "$WORK/reports"
python3 "$V/audit-stage102-build.py" "$WORK/reports/Stage102.Build.log" "$WORK/reports/Stage102.Build.exit"

# پاک‌کردن کش و پوشهٔ Build برنامه، پیش از Restore پروب، اوج مصرف فضا را کم می‌کند.
rm -rf -- "$WORK/cache" "$WORK/app"
mkdir "$WORK/probe"
STAGE101_CACHE="$WORK/cache-probe" STAGE101_RESTORE_TIMEOUT=600 \
  bash "$V/run-stage101.sh" "$ZIP" "$WORK/feed" "$WORK/probe" "$WORK/reports" probe
STAGE102_BUILD_TIMEOUT=900 \
  bash "$V/run-stage102-probe-build.sh" "$WORK/probe" "$WORK/reports"
python3 "$V/audit-stage102-build.py" "$WORK/reports/Stage102.probe.Build.log" "$WORK/reports/Stage102.probe.Build.exit"
```

`Stage102.FeedManifest.json` از همان ۸۴ آرشیو محلی آزموده‌شده ساخته شده و هش هشت مورد افزوده‌شده با مرحلهٔ ۱۰۱ مطابقت دارد. ابزار `fetch` دانلود را فقط با تطبیق هش و هویت قبول می‌کند. این مرحله فهرست محلی را راستی‌آزمایی کرد؛ دانلود دوبارهٔ تمام ۸۴ آرشیو آزمایش نشد. این فهرست به معنی اسکن آسیب‌پذیری‌ها یا تأیید رفتار زمان اجرا نیست.

## مرز نتیجه

نتیجهٔ Build صرفاً برای کپی محلی برنامه است. علت ۴۰۴ استقرار، صحت مجوزها و جداسازی مستأجر همچنان نیازمند شواهد مجاز همان محیط‌اند. برای دریافت شواهد پالایش‌شده، به `Stage99.fa.md` و قالب `stage99-deployment-template.json` مراجعه کنید. رمز، توکن، کوکی، رشتهٔ اتصال یا لاگ خام ارسال نشود.
