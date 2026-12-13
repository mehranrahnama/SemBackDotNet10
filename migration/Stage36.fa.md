# مرحلهٔ ۳۶ — ممیزی Analysis، مرتب‌سازی ذی‌نفعان و تاریخ PESTEL

این نسخه کل سورس .NET مرحلهٔ ۳۵ و تغییرات زیر را دارد. **Build کل بک‌اند و آزمون SQL Server و HTTP تأیید نشده‌اند.**

## تغییرات سورس

- `analysisDomain/model/entity/AnalysisAuditEntity.cs` و `analysisDomain/AnalysisModelConfiguration.cs`: نگاشت مشترک برای `StakeHolder`، `StakeHolderGroup`، `PorterGroup` و `PestelGroup` مطابق `db.sql`؛ `createdBy` و `modifiedBy` nullable و با نوع ذخیره‌سازی `int`، تاریخ‌ها `datetime NULL`، نسخه nullable و کلیدها با نوع ذخیره‌سازی `int`.
- `Data/SemDbContext.cs`: در درج، زمان ایجاد و آخرین تغییرِ ثبت‌نشده مقداردهی می‌شود. در ویرایش، زمان ایجاد دست‌نخورده می‌ماند و زمان آخرین تغییر به‌روز می‌شود.
- `analysisDomain/service/impl/pestel/PestelGroupServiceImpl.cs`: شاخهٔ به‌روزرسانی در صورت ارسال شناسهٔ غیرصفر رکورد موجود را می‌خواند و سپس تغییر می‌دهد؛ تاریخ ایجاد با مقدار پیش‌فرض جایگزین نمی‌شود.
- `analysisDomain/repository/stakeHolder/StakeHolderRepository.cs`: نام مرتب‌سازی `id` (بدون حساسیت به حروف) در کوئری صفحه به `StakeHolderId` نگاشت شده است. نام فیلد پاسخ تغییر نکرد.
- `Power` و `Interest` به‌صورت عدد nullable در مدل و به‌صورت متن در جدول نگاشت شده‌اند. این تغییر به‌تنهایی رفع خطای React را اثبات نمی‌کند.

## آزمون اجراشده

پروژهٔ مستقل `Stage36Smoke/Smoke.csproj` در کنار پوشهٔ اصلی در ZIP قرار دارد. Build این پروژه و اجرای آن با SQLite درون‌حافظه موفق شد: نگاشت ممیزی چهار موجودیت، خواندن تاریخ و نسخهٔ `NULL` از رکورد Porter، ثبت timestamp در درج و ویرایش، مرتب‌سازی و صفحه‌بندی ذی‌نفع با `id` و `ID`، و رفت‌وبرگشت مقادیر اعشاری `Power` و `Interest`. آزمون مدل و کوئری‌های انتخاب‌شدهٔ سورس را مستقیماً کامپایل می‌کند؛ برای سایر وابستگی‌ها از adapter آزمون استفاده می‌کند و از `SemDbContext` واقعی، مسیر HTTP یا خود سرویس PESTEL عبور نمی‌کند.

برای اجرای مجدد با SDK نسخهٔ ۱۰ و دسترسی به NuGet:

```bash
dotnet run --project Stage36Smoke/Smoke.csproj
```

## وضعیت باز

- Restore اصلی با فید محلی خطای `NU1101`/`NU1102` داد (از جمله `ClosedXML`، `Microsoft.Data.SqlClient` و نسخهٔ لازم بسته‌های `Microsoft.IdentityModel`). تلاش آنلاین هم با EOF/HTTP 429 روبه‌رو شد. Build بدون Restore نیز با همان خطاهای وابستگی متوقف شد، پیش از کامپایل کل پروژه. نسخهٔ بسته‌ها برای دورزدن این مانع تغییر نکرد.
- پس از Restore موفق، روی SQL Server آزمایشی: درج گروه ذی‌نفع، صفحه‌بندی با `orderBy=id` در هر دو جهت، درج و ویرایش گروه PESTEL، و خواندن گروه‌های Porter با `planId=140501` از مسیر HTTP بررسی شوند. مقادیر تاریخ و پاسخ `measureCatalog` نیز با قرارداد موردانتظار مقایسه شوند.
- سورس React دارای `ImportanceExpectationsMatrix` در ورودی‌ها پیدا نشد. برای رفع `getDisplayNumber() is undefined`، خود کامپوننت و نمونهٔ پاسخ واقعی `getAllWithPriority` بررسی شوند.
- DI عمومی `IUserService` و `IStoredAttachmentControllerService`، نوشتن مقادیر روزانه/انحراف و تطبیق `tblCriteria`/`tblActionCriteria` باز مانده‌اند.
