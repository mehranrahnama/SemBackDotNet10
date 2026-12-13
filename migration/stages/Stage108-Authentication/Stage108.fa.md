# SemBack .NET 10 — مرحلهٔ ۱۰۸: احراز هویت

این ZIP کل سورس یکپارچهٔ مرحلهٔ ۱۰۷ و پروژه‌های آزمون همراه آن را به‌همراه تغییرات ۱۰۸ دارد؛ بستهٔ انتشار سرور نیست. `db.sql`، خروجی Build، کش NuGet و `.nupkg` داخل آن نیستند. `db.sql` اجرا یا import نشد؛ مدل EF، کوئری‌های EF و فایل‌های SQL مرجع تغییر نکردند.

## بازتولید ساخت و آزمون

پیش‌نیاز: SDK `10.0.403`، Python 3.11+، Bash، curl و فضای کافی. از پوشهٔ بسته و checksum شروع کنید:

```bash
bundle="$PWD/SemBackDotNet10-Stage108-IntegratedSource.zip"
sha256sum -c SemBackDotNet10-Stage108-IntegratedSource.zip.sha256
work=$(mktemp -d "$PWD/sem108-test.XXXXXX")
unzip -q "$bundle" -d "$work/src"
cd "$work/src/SemBackDotNet10"
mkdir -p "$work/tmp"
export TMPDIR="$work/tmp" TMP="$work/tmp" TEMP="$work/tmp"
python3 migration/stages/Stage107-MvcRuntime/fetch-stage107.py \
  "$bundle" "$work/feed" "$work/feed-check.json"
dotnet restore SemBackDotNet10.csproj --source "$work/feed" \
  --packages "$work/packages" -p:NuGetAudit=false
dotnet build SemBackDotNet10.csproj -c Release --no-restore -p:RunAnalyzers=false
probe=migration/stages/Stage108-Authentication/SecurityChecks.csproj
dotnet restore "$probe" --source "$work/feed" -p:NuGetAudit=false
dotnet run --project "$probe" --no-restore \
  -p:LdapAssembly="$work/packages/system.directoryservices.protocols/10.0.0/lib/net10.0/System.DirectoryServices.Protocols.dll"
```

اسکریپت دریافت، هش ۸۴ ورودی را با manifest تطبیق می‌دهد. `Verification.json` نتیجهٔ این اجرا را ثبت می‌کند. برای بازسازی ZIP و checksum از نسخهٔ استخراج‌شده، هش ZIP مرجع Stage107 را هم بررسی کنید و اجرا کنید:

```bash
python3 "$work/src/SemBackDotNet10/migration/stages/Stage108-Authentication/pack-stage108.py" \
  /path/to/SemBackDotNet10-Stage107-IntegratedSource.zip "$work/src" \
  "$work/SemBackDotNet10-Stage108-IntegratedSource.zip"
```

در این اجرا، Restore برنامه و Build کامل Release روی SDK `10.0.403` موفق بود (۵۶۵ هشدار، صفر خطا) و هر ۲۱ آزمون ایزوله پاس شد. آزمون `SecurityChecks` کد تنظیمات، انتخاب ارائه‌دهنده و میان‌افزار claims را با اشیای آزمون اجرا می‌کند. پیاده‌سازی LDAP هم با گزینهٔ بالا کامپایل می‌شود، اما آزمون به LDAP، Keycloak یا SQL Server وصل نمی‌شود. ساخت بالا با تحلیل‌گر غیرفعال است و ممیزی امنیتی وابستگی‌ها نیست.

## تنظیمات و آزمون در محیط کنترل‌شده

- **محلی/JDBC:** کلید تصادفی با دست‌کم ۳۲ بایت UTF-8 را از سامانهٔ مدیریت اسرار به `sem__jwt__secret` تزریق کنید؛ مقدار را در سورس یا گزارش نگذارید. برای اجرای فقط محلی، `Authentication__KeycloakEnabled=false` را صریحاً تنظیم کنید، حتی اگر فایل پایه Authority دارد. `Authentication__LocalAudience` مستقل است؛ اگر مشخص نشود، `Authentication__Audience` و سپس `sem-api` استفاده می‌شود. کلید و Audience هنگام شروع خوانده می‌شوند؛ پس از تغییر، فرایند را بازراه‌اندازی کنید. آزمون با `method: "local"` انجام شود. خطای رمز محلی به LDAP ارسال نمی‌شود. برای حالت سازگاری بدون `method`، فقط نبود حساب JDBC اجازهٔ مراجعه به LDAP را می‌دهد.
- **LDAP:** همان endpoint با `method: "ldap"` و ترجیحاً `registrationId` مشخص. حساب LDAP باید قبلاً برای همان مستأجر و همان provider نگاشت شده باشد. قالب تنظیم `LdapUrl` در این مرحله فقط URI میزبان/پورت است؛ Base DN در فیلد جدا است. `ldaps` از TLS و `ldap` از StartTLS پیش از اولین bind استفاده می‌کند؛ گواهی باید معتبر و مورد اعتماد میزبان اجرا باشد. تنظیم و عملکرد واقعی TLS باید در محیط آزمایشی بررسی شود. LDAP نیز برای صدور توکن SEM به کلید محلی نیاز دارد.
- **Keycloak:** `Authentication__KeycloakEnabled=true`، `Authentication__Authority` (URL صحیح Realm با HTTPS) و `Authentication__Audience` (Audience API) را تنظیم کنید. Access token را از جریان عادی OIDC دریافت و مستقیماً به یک endpoint محافظت‌شدهٔ مناسبِ محیط تست ارسال کنید؛ `/auth/login` رمز را به Keycloak نمی‌فرستد. تنظیم فعلی JWT با `RS256`، claim از نوع `typ: Bearer`، یک `tenant_id` منطبق و نگاشت `sub` به حساب SEM کار می‌کند. نقش‌های مجوزدهی از SEM خوانده می‌شوند. HTTP فقط برای Realm روی loopback در Development با انتخاب صریح مجاز است.
- **پیشگیری از تغییر پایگاه داده در راه‌اندازی آزمون:** `Database__ApplyEfMigrationsOnStartup=false` را صریحاً تنظیم کنید. از محیط/پایگاه تست استفاده کنید؛ ورود موفق برای نگه‌داری session در پایگاه تست می‌نویسد. هیچ DDL یا `db.sql` اجرا نکنید. محدودساز ورود درون هر نمونه و براساس IP اتصال است؛ پشت پراکسی ممکن است کاربران یک IP مشترک داشته باشند و شمارنده بین نمونه‌ها مشترک نیست.

## تشخیص پاسخ‌ها

برای `POST /sem/api/v1/auth/login` در همان انتشار، فقط status، کد خطای JSON، روش انتخابی، `PathBase` مؤثر و **وجود یا نبود** تنظیمات را ثبت کنید. بدنهٔ درخواست، رمز، کلید، توکن، header احراز هویت، connection string و لاگ خام لازم نیست.

- اگر برنامه پاسخ `503` با `error=AUTHENTICATION_NOT_CONFIGURED` بدهد، کنترلر به‌دلیل غیرفعال بودن صدور توکن محلی وارد بررسی JDBC/LDAP نشده است. `503` بدون این کد به‌تنهایی چنین نتیجه‌ای نمی‌دهد. در محیط غیر Development، اگر هیچ طرحی فعال نباشد برنامه در startup متوقف می‌شود.
- برای ۴۰۴، `deployment-evidence.json` پالایش‌شده را از همان نمونه و همان انتشار جمع کنید. برای مسیرهای Stage99 از قالب همان مرحله استفاده کنید. اگر ۴۰۴ مربوط به ورود است، `method`، `status`، محل تولید پاسخ (برنامه یا پراکسی)، اثرانگشت انتشار، `PathBase` مؤثر، مسیر قبل و بعد از پراکسی، و نام endpoint تطبیق‌یافته یا نبود آن را فقط برای `auth/login` جداگانه ثبت کنید؛ قالب و اعتبارسنج Stage99 مخصوص پنج مسیر قبلی‌اند. نتیجهٔ Build و آزمون محلی نه رفع ۴۰۴ را ثابت می‌کند و نه رفتار SQL Server، LDAP، Keycloak، مجوزها یا جداسازی مستأجر روی استقرار را.
