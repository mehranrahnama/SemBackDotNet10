# مرحلهٔ ۶۸ — مرتب‌سازی صفحه‌بندی ذی‌نفعان

**مبنای تحویل:** `SemBackDotNet10-Stage67.zip`. تغییر فقط در دو Repository خواندن انجام شد؛ سورس مسیر اصلی، DTOها، قرارداد پاسخ، `PageUtils`، DI و وضعیت مسیرهای نوشتن تغییر نکردند.

## علت و اصلاح

`PageUtils` مرتب‌سازی را روی نوعی اعمال می‌کند که کوئری برمی‌گرداند. در این مسیرها نوع خروجی DTO است، نه موجودیت EF. به همین دلیل مرتب‌سازی بر اساس `id` بدون نگاشت محلی با `Unknown sort property` متوقف می‌شود.

- `POST /api/v1/stakeholder/page`: `id` به `StakeHolderDto.StakeHolderId` نگاشت می‌شد؛ این مرحله فقط آزمون رگرسیون اضافه کرد.
- `POST /api/v1/stakeholdergroup/page`: نگاشت `id` به `StakeHolderGroupDto.StakeHolderGroupId` در `analysisDomain/repository/stakeHolder/StakeHolderGroupRepository.cs` اضافه شد.
- `POST /api/v1/stakeholderneedsPriority/page`: نگاشت `id` به `StakeHolderNeedsPriorityDto.StakeHolderNeedsPriorityId` در `analysisDomain/repository/stakeHolder/StakeHolderNeedsPriorityRepository.cs` اضافه شد. این شناسهٔ **نیاز** است، نه `StakeHolderId` که کلید ذی‌نفع مرتبط است.

مبنای تطبیق: `PageUtils.java` کلید مرتب‌سازی را به `PageRequest` می‌دهد، JPQL گروه شناسهٔ `stkgp.id` و JPQL اولویت نیازها شناسه‌های جداگانهٔ `needs.id` و `stk.id` را انتخاب می‌کند. کلیدهای اصلی سه جدول متناظر در `db.sql` به‌ترتیب `StakeHolderId`، `StakeHolderGroupId` و `StakeHolderNeedsPriorityId` هستند. این تطبیق با خواندن سورس و DDL انجام شد؛ اجرای Java در این مرحله انجام نشد.

## شواهد

آزمون `Stage68StakeholderPaging` همان متدهای Repository، موجودیت‌ها، DTOها و `PageUtils` را از سورس برنامه کامپایل می‌کند و روی SQLite حافظه‌ای با `DbContext` کوچک آزمایشی اجرا می‌کند. ترتیب صعودی و نزولی، حساس نبودن نام `id` به حروف، صفحهٔ دوم و خارج از محدوده، پذیرش نام قبلی فیلد DTO، رد فیلد نامعتبر و حفظ فیلترها و تعداد کل بررسی شدند.

- نسخهٔ ۶۷: ۱۱ پاس، ۱۰ شکست با `Unknown sort property` فقط در دو Repository مجاور؛ ۷ بررسی مسیر ذی‌نفعان پاس شد.
- نسخهٔ ۶۸: ۲۱ پاس، صفر شکست؛ Build پروژهٔ آزمون بدون هشدار و خطا.

لاگ‌ها در `SemBackDotNet10/migration/verification/Stage68.Fixture.*.log` و دستور بازتولید در `Stage68StakeholderPaging/README.md` هستند.

## موارد باز

این نتیجه محدود به Repository در fixture است؛ HTTP، Model Binding، مجوزها، tenancy، SQL Server، نسخهٔ نصب‌شده و Restore/Build کل برنامه تأیید نشده‌اند. قدم بعدی اجرای مجاز درخواست‌های HTTP صعودی و نزولی روی محیط آزمایشی SQL Server است. خطای React به سورس کامپوننت یا sourcemap و پاسخ پاک‌سازی‌شدهٔ Network نیاز دارد؛ برای خطای LDAP نیز stack trace پاک‌سازی‌شده لازم است. SQL مرحلهٔ ۴۲ اجرا نشد و هیچ مسیر نوشتن غیرفعالی فعال نشد.
