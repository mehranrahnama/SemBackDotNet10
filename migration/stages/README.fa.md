# فهرست فایل‌های ادغام‌شدهٔ SemBack

سورس مرحلهٔ ۱۰۲ پایه است. همهٔ فایل‌های آرشیوهای منتشرشدهٔ ۱۰۳ تا ۱۰۷، با مسیرهای نسبی اصلی، در پوشه‌های متناظر همین مسیر قرار دارند. فایل `StageArchives.Manifest.json` مسیر مبدأ، مسیر مقصد و SHA-256 هر فایل را ثبت می‌کند. راهنماها، اسکریپت‌ها، شواهد و پروژه‌های آزمون قدیمی که از قبل در سورس ۱۰۲ هستند، در محل قبلی دست‌نخورده مانده‌اند. فایل‌های مهاجرت آرشیو ۷۶ از قبل در سورس ۱۰۲ حضور دارند؛ فقط نسخهٔ قدیمی و متفاوت `ReportedEndpoints.fa.md` در `Stage76-Archive` حفظ شده است. سورس قدیمی مرحلهٔ ۷۶ روی سورس جدید نوشته نشده است.

در `SemBackDotNet10.csproj`، `migration/stages/**` به `DefaultItemExcludes` افزوده شده تا فایل‌های آرشیوی در ورودی‌های پیش‌فرض Build و Publish قرار نگیرند. ارزیابی MSBuild با SDK `10.0.403`، فهرست آیتم‌های اصلی و فرادادهٔ کپی را قبل و بعد یکسان نشان داد؛ Restore، Build و Publish تازه انجام نشد. فایل‌های موقت، کش، باینری‌ها و بسته‌های NuGet به ادغام افزوده نشده‌اند؛ `db.sql` بیرون آرشیو و صرفاً مرجع است.

## بازتولید

آرشیوهای ورودی و فایل‌های SHA-256 آن‌ها باید در یک پوشه باشند (`INBOX`). مسیر اسکریپت `merge-stage-archives.py` در همین پوشهٔ `migration/stages` است. ابتدا سورس مرحلهٔ ۱۰۲ را در مقصدی تازه استخراج کنید، سپس اسکریپت را با مسیر پوشهٔ ورودی و ریشهٔ استخراج صدا بزنید:

```bash
unzip "$INBOX/SemBackDotNet10-Stage102.zip" -d "$OUT"
python3 /path/to/merge-stage-archives.py "$INBOX" "$OUT"
```

برای تکمیل بازتولید، اسکریپت، این راهنما و گزارش ارزیابی MSBuild را به `SemBackDotNet10/migration/stages/` کپی کنید و خط زیر را به اولین `PropertyGroup` فایل پروژه اضافه کنید:

```xml
<DefaultItemExcludes>$(DefaultItemExcludes);migration/stages/**</DefaultItemExcludes>
```

گزارش‌های مرحله‌ای وضعیت همان زمان را ثبت می‌کنند و نباید به‌عنوان تأیید رفع ۴۰۴ یا رفتار محیط مستقر تفسیر شوند.


## تحویل فعلی

- [Stage114 — بازسازی](Stage114-ActionPlanCreatePreflight/Stage114.fa.md)
- [Stage115 — مرز دسترسی](Stage115-ActionPlanAccessBoundary/Stage115.fa.md)
