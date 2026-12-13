# مرحلهٔ ۵۲ — جداسازی خواندن نقش از تغییر نقش

`ActionActPlanServiceImpl` فقط دو عملیات از `IUserRoleService` استفاده می‌کرد: خواندن نام نقش‌های کاربر جاری در ProgressGrid و خواندن ارتباط‌های نقش برای شناسهٔ کاربر در UserAccess. این دو مصرف به `IUserRoleReader` منتقل شدند. خواننده به‌صورت scoped در `Program.cs` ثبت شده و همان `IUserRoleRepository` قبلی را استفاده می‌کند. خواندن نقش کاربر جاری همچنان از `SecurityUtils.GetCurrentUserId()` استفاده می‌کند، در نبود هویت/شناسه با همان `UnAuthorizedException` متوقف می‌شود و نام نقش‌ها را از repository می‌گیرد، نه claim نقش. خواندن بر اساس شناسهٔ صریح یک عملیات داخلی است و معنای مجوز برای endpoint یا خواندن بین tenantها ندارد؛ قواعد فراخواننده و SQL repository تغییر نکردند.

تغییر کامل `IUserService` در `UserRoleServiceImpl` انجام نشد. سرویس قدیمی هم lookup کاربر دارد و هم `DeactivateUser`؛ Java در `deactivateUser` نشست‌ها را با گردآوری refresh token حساب‌ها، افزودن به blacklist و حذف refresh tokenها باطل می‌کند. `IUserDirectory` فقط خواندنی است و جایگزین معتبر برای این عملیات نیست. `UserRoleServiceImpl`، مسیرهای تغییر نقش و ابطال نشست و ثبت قبلی `IUserRoleService` دست‌نخورده‌اند. خطای DI مربوط به سرویس قدیمی با این تغییر لزوماً رفع نمی‌شود و این مرحله نتیجهٔ جدیدی برای راه‌اندازی میزبان ندارد.

## بررسی

از ریشهٔ بسته، با SDK .NET 10:

```bash
dotnet run --project Stage52RoleReader/RoleReader.csproj --disable-build-servers
```

این پروژه کد واقعی `UserRoleReader`، `SecurityUtils` و exception را با یک repository آزمایشی اجرا می‌کند. هر ۸ سناریو گذشت: بدون context، principal بی‌هویت، فقدان شناسه، شناسهٔ نامعتبر، تقدم claim شناسه و استفاده از نقش‌های repository، fallback شناسه، عبور بدون تغییر شناسهٔ صریح و scoped بودن خواننده. این آزمون ثبت خواننده در container کوچک را می‌سنجد، نه DI کامل میزبان، EF/SQL Server یا HTTP. تطبیق سورس با بستهٔ ۵۱ نشان داد `UserRoleServiceImpl` تغییر نکرده است.

Restore کامل میزبان در این نشست با نبود بسته‌ها پس از خطای HTTP 429 و timeout دریافت متوقف شد؛ Build کامل مرحلهٔ ۵۲ و اجرای مجدد `verify-stage51-host.sh` انجام نشد. Build موفق مرحلهٔ ۵۱ مربوط به نسخهٔ قبل از این تغییر است. SQL مرحلهٔ ۴۲ اجرا نشد و هیچ مسیر نوشتن جدیدی فعال نشد.

گام بعدی: پس از Restore و Build کامل، راه‌اندازی سخت‌گیرانه را دوباره بسنجید. برای جایگزینی `IUserService` در سرویس قدیمی، lookup و ابطال نشست را جداگانه با حدود مجوز، رفتار معادل Java و آزمون تراکنش/rollback بررسی کنید؛ خوانندهٔ جدید را جایگزین عملیات نوشتن نکنید.
