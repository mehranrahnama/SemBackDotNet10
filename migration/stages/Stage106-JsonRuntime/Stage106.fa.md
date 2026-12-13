# مرحلهٔ ۱۰۶ — آزمون مستقل بارگذاری Newtonsoft.Json

دو پروژهٔ کنسولی کوچک در .NET 10، یکی با نسخهٔ دقیق `13.0.3` و دیگری با `13.0.4`، از منبع محلی دو بسته‌ای Restore، به‌صورت Release بیلد و اجرا شدند. SHA-256 آرشیوها با فهرست مرحلهٔ ۱۰۲ و فایل DLL بارگذاری‌شده با فایل خروجی و دارایی داخل همان آرشیو تطبیق داده شد. پیش از فراخوانی صریح `Assembly.Load`، اسمبلی در فرایند کنسولی مشاهده نشد. `AssemblyVersion` هر دو `13.0.0.0` است، اما `InformationalVersion` و SHA-256 آن‌ها متفاوت‌اند. در هر دو آزمون مسیر دارایی انتخاب‌شده `lib/net6.0/Newtonsoft.Json.dll` است.

خلاصه‌های آرشیوی مرحلهٔ ۱۰۲ در گراف پروژهٔ پروب `13.0.3` و در گراف برنامه `13.0.4` را فهرست می‌کنند. DLL موجود در پوشهٔ محلی `stage98-work/fixed/build-output` نیز از نظر بایت با دارایی `13.0.3` یکسان است. این مقایسهٔ فایل روی دیسک، شاهد بارگذاری آن در پروب قدیمی یا پروب مرحلهٔ ۱۰۲ نیست.

**حد نتیجه:** نه برنامه و نه پروب کامل MVC در مرحلهٔ ۱۰۶ Restore، Build یا اجرا نشدند. این مرحله علت NU1603 یا ۴۰۴ را رفع نمی‌کند و دربارهٔ SQL Server، مجوزها یا جداسازی مستأجر نتیجه‌ای ندارد. سورس و `db.sql` تغییر نکردند و `db.sql` اجرا یا وارد نشد. بستهٔ گزارش هیچ `.nupkg` یا DLL توزیع نمی‌کند.

## بازتولید

پیش‌نیاز: Bash، Python 3.11+، SDK `10.0.403` و آرشیو Stage 102. فرمان‌های اول را از پوشه‌ای اجرا کنید که ZIPها و checksumها در آن قرار دارند؛ سپس بستهٔ گزارش را استخراج کنید. فقط دریافت دو آرشیو نیاز به اینترنت دارد؛ Restoreهای آزمایشی صرفاً منبع محلی دارند.

```bash
sha256sum -c SemBackDotNet10-Stage102.zip.sha256 SemBackDotNet10-Stage106-JsonRuntime.zip.sha256
unzip SemBackDotNet10-Stage106-JsonRuntime.zip -d stage106-report
T=$(mktemp -d)
mkdir "$T/feed"
for v in 13.0.3 13.0.4; do
  n="newtonsoft.json.$v.nupkg"
  curl -fsS --proto '=https' -o "$T/feed/$n" \
    "https://api.nuget.org/v3-flatcontainer/newtonsoft.json/$v/$n"
done
bash stage106-report/run-stage106.sh \
  SemBackDotNet10-Stage102.zip "$T/feed" "$T/run"
```

برای بازتولید مقایسهٔ اختیاری، مسیر DLL محلی مرحلهٔ ۹۸ را به‌عنوان آرگومان چهارم بدهید. بدون این آرگومان، فقط مقدار `optional_local_dll_comparison` برابر `null` است. خروجی قابل مقایسه `results/Stage106.Runtime.json` است. زمان‌های Restore و Build در لاگ‌ها ممکن است فرق کنند.

برای تعیین اسمبلی واقعی پروب MVC، همچنان به منبع کاملِ مطابق هش مرحلهٔ ۱۰۲ و Restore/Build/اجرای پروب ایزوله نیاز است. پیگیری ۴۰۴ مستقل است و به فایل پالایش‌شدهٔ `deployment-evidence.json` از همان نمونه و انتشار نیاز دارد.
