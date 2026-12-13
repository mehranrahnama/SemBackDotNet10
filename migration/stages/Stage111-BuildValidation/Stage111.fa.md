# Stage111 — اعتبارسنجی ساخت و آزمون Kestrel

`run-validation.py` روی یک کپی جداگانه از سورس اجرا می‌شود (Restore و Build فایل‌های `obj` و `bin` را در همان کپی می‌سازند). اجراگر نسخهٔ SDK، Restore پروژهٔ آزمون و وابستگی آن به پروژهٔ اصلی، Build واقعی Release و نتیجهٔ آزمون Kestrel را جداگانه ثبت می‌کند. اگر هر مرحله شکست بخورد یا از مهلت عبور کند، مراحل بعدی اجرا نمی‌شوند. عبور از Kestrel مستلزم دریافت دقیق مجموعهٔ ده آزمون تعریف‌شده است.

از ریشهٔ بسته، با Python 3.9+ و SDK .NET 10:

```text
python SemBackDotNet10/migration/stages/Stage111-BuildValidation/test-run-validation.py -v
python SemBackDotNet10/migration/stages/Stage111-BuildValidation/run-validation.py --out stage111-evidence --timeout 600
```

برای استفاده از منبع محلی NuGet، `--source PATH_TO_LOCAL_FEED` را اضافه کنید. مسیر خروجی باید تازه و خارج از پروژهٔ اصلی باشد؛ `result.json` گزارش خلاصه است و لاگ‌های محلی در همان مسیر می‌مانند. بسته‌های `.nupkg` به سورس ضمیمه نشده‌اند. در حالت منبع محلی، NuGet Audit برای جلوگیری از نیاز به منبع آنلاین غیرفعال می‌شود؛ بررسی امنیتی وابستگی‌ها را جداگانه انجام دهید.

میزبان Kestrel با تنظیمات و احراز هویت مصنوعی فقط روی `127.0.0.1` و یک پورت آزاد اجرا می‌شود. نقطهٔ ورود SemBack اجرا نمی‌شود. این آزمون به `db.sql`، SQL Server، LDAP، Keycloak یا سرویس‌های خارجی متصل نمی‌شود و رفتار محیط مستقر را اثبات نمی‌کند. `direct-check.py` مسیر جایگزین برای کامپایل مستقیم است و جایگزین Restore/Build استاندارد نیست.
