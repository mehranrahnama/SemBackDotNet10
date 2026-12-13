# تحویل‌نامهٔ اپراتور SemBack — مرحلهٔ ۱۰۳

این بسته فقط برای جمع‌آوری و مرور آفلاین شواهد خطای ۴۰۴ است. هیچ مشاهده‌ای از استقرار داخل بسته نیست. ابزار همان ابزار مرحلهٔ ۹۹ است و مبنای محلی آن از مرحلهٔ ۹۸ می‌آید؛ هش مبنای محلی، هش انتشار نیست. سورس و Build مرحلهٔ ۱۰۲ تغییر نکرده‌اند.

## چه فایلی تکمیل و تحویل شود؟

از اطلاعات مجازِ موجود برای **یک نمونه و یک انتشار** استفاده کنید. از الگو برای هر نمونه و انتشار یک کپی جدا بسازید. خروجی موردنیاز برای ادامهٔ بررسی `deployment-evidence.json` است. فایل `deployment-review.json` اختیاری است. لاگ خام، URL کامل، query string، شناسهٔ واقعی، توکن، کوکی، رمز یا اطلاعات اتصال را وارد یا ارسال نکنید. مقدار نامعلوم `null` بماند. راهنمای دقیق هر فیلد در `SemBackDotNet10/migration/Stage99.fa.md` است.

از پوشهٔ فایل‌های دریافتی، پیش از استخراج checksum را بررسی کنید:

```bash
sha256sum -c SemBackDotNet10-Stage103-Operator.zip.sha256
```

پس از استخراج، از ریشهٔ بسته با Python 3.9 یا جدیدتر اجرا کنید:

```bash
set -e
export PYTHONDONTWRITEBYTECODE=1
V=SemBackDotNet10/migration/verification
python3 "$V/test-review-stage99-deployment.py"
python3 "$V/review-stage99-deployment.py" "$V/stage99-deployment-template.json"
cp -n "$V/stage99-deployment-template.json" deployment-evidence.json
# پس از تکمیل فایل از روی شواهد پالایش‌شده:
python3 "$V/review-stage99-deployment.py" deployment-evidence.json > deployment-review.json
```

اجرای ابزار روی الگو، فعل و قالب هدف هر مسیر را نشان می‌دهد؛ آن‌ها را جایگزین **فعل و مسیر مشاهده‌شده** نکنید. برای مبدأ ۴۰۴ حدس نزنید؛ اگر مستند نیست، `origin` را `null` بگذارید. `expected_sha256` فقط از مرجع معتبر همان انتشار و همان DLL، و `deployed_sha256` فقط از DLL واقعاً مستقر گرفته شود. پاسخ ۵۰۳ برای `cartable` همان ۵۰۳ ثبت می‌شود، نه ۴۰۴.

`awaiting-observation` یعنی هنوز وضعیت HTTP ثبت نشده است. کد خروج صفر صرفاً نشان می‌دهد قالب ورودی پذیرفته و گزارش تولید شده است؛ نه اینکه مشکل رفع شده باشد. ابزار هیچ درخواست شبکه‌ای نمی‌فرستد و میزبان، SQL Server و `db.sql` را اجرا نمی‌کند. شواهد DBA، مجوزها و جداسازی مستأجرها جداگانه بررسی می‌شوند.

## گزارش‌های تحویل

`Stage103.Offline.Tests.log` حاصل بازاجرای آزمون‌های ابزار و `Stage103.Empty.Review.json` خروجی الگوی دست‌نخورده است. داده‌های آزمون ساختگی‌اند و شواهد استقرار نیستند.
