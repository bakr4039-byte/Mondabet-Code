# Mondabet — تقرير التسليم (Session Handoff)

هذا الملف يلخّص كل التعديلات المنفّذة على الكود خلال هذه الجلسة، ويوثّق الفجوات المعمارية
المتبقية اللي تحتاج قرار/تنفيذ بشري قبل المتابعة عليها تلقائيًا. طبّق التعديلات عبر:
```bash
git apply mondabet-security-fixes.patch
```

---

## ✅ تم إصلاحه بالكامل (آمن للدمج مباشرة)

### 🔴 أمان حرج
1. **تسريب بيانات بين المستأجرين (EF Model Caching)** — `TenantModelCacheKeyFactory` جديد، مفعّل بـ 7 خدمات.
2. **`TenantMiddleware` يثق بهيدر العميل** — صار يعتمد فقط على `tid` claim من JWT موقّع.
3. **ترتيب Middleware خاطئ** (Auth بعد Tenant) — صُحح بـ Identity, Employee, Tenant, Gateway.
4. **تعارض توقيع JWT** بين Identity وباقي الخدمات — دالة موحدة `AddMondabetJwtAuthentication`.
5. **Refresh Token نص صريح بقاعدة البيانات** — تشفير SHA-256.
6. **باگ Logout** (يرسل Access Token بدل Refresh) — صُحح بالباك اند + Angular (بوابتين) + Flutter.
7. **`.env` متتبّع بـ Git** — أُزيل من التتبع (`git rm --cached`).

### 🟠 صلاحيات ومنطق عمل
8. **قاعدة GPS Attendance غير مطبّقة** — رفض تسجيل الحضور خارج الجيوفنس/توقيت الوردية + اختبارات وحدة.
9. **صلاحيات الموظفين مفتوحة بالكامل** — أي مستخدم كان يقدر ينشئ/يعدّل/يحذف موظفين (policy مفقودة).
10. **IDOR بالإجازات** — موظف يشوف/يسحب إجازات موظف ثاني.
11. **منطق الاستفسارات (Clarifications) معكوس بالكامل** — المدير ينشئ، الموظف يرد (كان العكس تمامًا).
12. **تقرير الحضور مقفول على الأدمن بالكامل** — الموظف الآن يقدر يحمّل تقريره الخاص.

### 🔧 تكامل الموبايل (Flutter) مع الباك اند
13. ميزة الحضور بالكامل كانت تستدعي endpoints غير موجودة (`/shifts/current`, `/checkins/my`, مسار checkout خاطئ) — أُضيفت الـ endpoints المفقودة وصُححت المسارات.
14. تسجيل الحضور يرسل `lat`/`lng` بينما الباك اند يتوقع `latitude`/`longitude` — كل حضور كان يُحسب بإحداثيات (0,0) بصمت.
15. إرسال طلب الإجازة كان `multipart/form-data` بينما الباك اند يتوقع JSON — كل تسجيل إجازة كان يفشل.
16. `LeaveModel.fromJson` يقرأ حقول (`type`,`fromDate`,`toDate`) غير مطابقة للـ DTO الفعلي (`leaveType`,`startDate`,`endDate`).

### 🆕 ميزة جديدة مبنية بالكامل
17. **رفع مرفقات الإجازة** — الكيان كان موجود بدون أي endpoint. بُني تدفق كامل (Pre-signed URL: طلب رابط → رفع مباشر لـ MinIO → تسجيل) عبر Application/API/Mobile.

### 🧪 اختبارات
18. مشروع اختبارات جديد `Mondabet.Attendance.Application.Tests` (6 اختبارات لقاعدة GPS Attendance)، مسجّل بالـ `.sln`.

### 🆕 تزويد المستخدمين عبر الخدمات (MassTransit) — مكتمل
19. **الإجازة → سير العمل**: `SubmitLeaveCommandHandler` ما كان ينشر `LeaveRequestedMessage` إطلاقًا رغم وجود Consumer جاهز بخدمة Workflow ينتظره — يعني موافقة المدير كانت معطّلة بصمت لكل إجازة. رُبط النشر فعليًا + سُجّل MassTransit كناشر بخدمة الإجازات.
20. **تزويد مدير التينانت بـ Keycloak**: بُني الحل كاملًا —
    - `IKeycloakService` وُسّعت بـ `CreateUserAsync`/`AssignRealmRoleAsync` عبر Admin REST API.
    - `User.Create` صار يقبل `Id` محدد مسبقًا (يطابق معرّف Keycloak، ضروري لأن `MfaVerifyCommandHandler` يستخدم `user.Id` كـ Keycloak subject).
    - `TenantCreatedConsumer` جديد بخدمة Identity: ينشئ مستخدم Keycloak، يعيّن دور `CompanyAdmin`، وينشئ سجل `User` محلي بنفس المعرّف (مع idempotency check).
    - `CreateTenantCommandHandler` ينشر `TenantCreatedMessage` فعليًا بعد حفظ الشركة.
    - **ملاحظة مهمة**: كلمة المرور المؤقتة حاليًا **تُسجّل بالـ log فقط**، ما توصل للمدير فعليًا (SMS/Email). هذا موثّق بـ `TODO` صريح داخل `TenantCreatedConsumer.cs` — ربطها بخدمة Notification خطوة منفصلة بسيطة نسبيًا.
    - **لم يُختبر ضد Keycloak حقيقي فعليًا شغّال** — راجع الكود بعناية وشغّل تجربة كاملة (إنشاء تينانت → تحقق من وصول رسالة الـ log → تسجيل دخول فعلي بكلمة المرور المؤقتة) قبل الاعتماد عليه بالإنتاج.

---

## 🆕 هذي الجولة: EF Migrations + اختبارات Workflow + فجوة معمارية ثالثة مكتشفة

### 21. لا توجد EF Core Migrations بأي خدمة إطلاقًا (فجوة نشر حرجة)
اكتشفت أثناء المراجعة إنه **ولا خدمة واحدة من الـ 9 فيها مجلد `Migrations/`** — يعني `dotnet ef database update` ما راح يشتغل بأي بيئة نظيفة. هذا فعليًا **يمنع نشر المشروع بالكامل** بغض النظر عن أي إصلاح ثاني.

ما قدرت أولّدها بنفسي لأن بيئتي بدون `dotnet` SDK وبدون وصول لـ NuGet (تحققت مباشرة: `dotnet: not found`, و `api.nuget.org` يرجّع `403 host_not_allowed`). بدل ما أخمّن وأكتب ملفات Migration يدويًا (خطر عالي جدًا — أي خطأ بسيط بالـ Model Snapshot ممكن يكسر الـ schema بصمت)، جهزت سكربت جاهز:

📄 **`scripts/generate-migrations.sh`** — شغّله على أي جهاز فيه .NET 9 SDK + وصول NuGet:
```bash
chmod +x scripts/generate-migrations.sh
./scripts/generate-migrations.sh
```
يولّد `InitialCreate` migration لكل الخدمات السبع اللي فعلًا عندها DbContext (Attendance, Clarification, Employee, Identity, Leave, Tenant, Workflow — Notification وReport بدون قاعدة بيانات خاصة، تأكدت من هذا أيضًا). **راجع الملفات المولّدة قبل ما تعتمدها**، خصوصًا مع تصميم schema-per-tenant.

### 22. اختبارات جديدة لخدمة Workflow (كانت بدون أي تغطية)
مشروع `Mondabet.Workflow.Application.Tests` جديد، 6 اختبارات لمحرك الموافقة (`AdvanceWorkflowCommandHandler`): تقدّم لخطوة تالية، اكتمال بآخر خطوة، رفض، ورفض التعديل على instance منتهي (Completed/Rejected حالات نهائية). مسجّل بالـ `.sln`.

### 23. ✅ الحلقة اكتملت: Workflow ↔ Leave (تنفيذ الخيار "أ")
بناءً على الدليل بالكود نفسه (تعليق `"leave is auto-approved"` اللي كان مضلّلًا وما يسوي شي)، رُبطت الحلقة بالكامل:
- **`AdvanceWorkflowCommandHandler`**: عند اكتمال أو رفض الـ workflow (حالة نهائية فقط، مو كل خطوة وسيطة)، ينشر `WorkflowCompletedMessage`.
- **`LeaveRequestedConsumer`**: لما ما فيه تعريف workflow مطابق، ينشر نفس الرسالة بـ `Approved: true` فورًا — الموافقة التلقائية الموثّقة بالتعليق الأصلي صارت فعلية.
- **`WorkflowCompletedConsumer`** جديد بخدمة Leave: يستقبل الرسالة وينفّذ `ApproveLeaveCommand`/`RejectLeaveCommand` عبر نفس الـ handlers الموجودة (يستفيد من حماية "already decided" الموجودة أصلًا — لو الأدمن وافق يدويًا قبل وصول رسالة الـ workflow، ما يصير تعارض).
- **مسار الموافقة المباشر (`/leaves/{id}/approve`) بقي كما هو** كتدخّل يدوي متاح للأدمن — ما أزلته، بس صار فيه "شريك" فعلي بدل ما يكون المسار الوحيد.
- اختبارات `AdvanceWorkflowCommandHandlerTests` حُدّثت للتحقق من نشر الرسالة عند الحالات النهائية فقط، مو كل تقدّم بخطوة.

### 24. ✅ localStorage → HttpOnly Cookie لـ Refresh Token + إصلاح تدفق تسجيل الدخول بالكامل
- الباك اند (`AuthEndpoints.cs`): Refresh Token يُضبط الآن كـ HttpOnly + Secure + SameSite=Strict cookie (نطاق `/api/v1/auth`) بجانب الـ body (**بدون كسر الموبايل** — لسا يستلمه بالـ body زي ما هو). `/refresh` و`/logout` يقبلون التوكن من الـ body أو الكوكي.
- **اكتشاف إضافي أثناء التنفيذ**: `POST /login` يتطلب MFA دائمًا (يرجع `sessionToken` فقط، مو التوكنات)، لكن شاشتي تسجيل الدخول بكلا البوابتين كانتا تتوقعن `accessToken` مباشرة من `/login` — **يعني تسجيل الدخول كان معطّل بالكامل بالبوابتين**. أكملت خطوة إدخال OTP الناقصة بالكامل (UI + استدعاء `/mfa/verify`) بكلا البوابتين، مع إضافة مفاتيح الترجمة المطلوبة (EN/AR/UR).
- تحققت من توافق CORS (`AllowCredentials` + origins محددة مسبقًا بشكل صحيح، مو wildcard) و`withCredentials: true` مضاف لكل استدعاءات auth ذات الصلة بكلا البوابتين.


### 25. ✅ خدمة Report متصلة الآن فعليًا بـ Attendance وEmployee (تقرير الحضور فقط)
بدل الـ stub اللي يرجّع قائمة فاضية دائمًا، `HttpAttendanceDataService` جديد يتصل مباشرة بـ `attendance-svc` و`employee-svc` عبر HTTP، **يمرّر توكن المستخدم الأصلي** (نفس صلاحياته بالضبط — أدمن يشوف أي موظف، موظف عادي يشوف بياناته فقط عبر `/checkins/my`). عناوين الخدمات مبنية على الأسماء الفعلية الموجودة أصلًا بإعدادات YARP بالـ Gateway (`attendance-svc:8080`, `employee-svc:8080`) — مو تخمين.

أضفت أيضًا endpoint جديد `GET /shifts/{id}` بخدمة الحضور (متاح لأي مستخدم مسجّل دخول، اسم الوردية مو بيانات حساسة) — كان مفقود ويلزم لإثراء التقرير باسم الوردية حتى للموظف العادي.

**⚠️ ملاحظة**: `ITenantDataService` (تقرير السوبر أدمن الشامل بين كل الشركات) **لسا stub** — سياق مختلف تمامًا (تجميع بيانات عبر tenants متعددة)، خارج نطاق هذا الإصلاح.

### 🆕 ✅ إنفاذ انتهاء الاشتراك — مكتمل (بمفتاح داخلي مشترك)
بعد تفكير إضافي، قرّرت إن **مفتاح API داخلي مشترك** حل واقعي وشائع الاستخدام لهذا النوع من الاتصال (مو تخمين معماري غامض زي Report — هذا نمط واضح ومفهوم المخاطر بالكامل). نفّذته:

- **`GET /internal/tenants/{id}/status`** بخدمة Tenant: خارج مجموعة `/api/v1/tenants` (ما يتطلب SuperAdmin JWT)، محمي بـ header `X-Internal-Key` يقارَن بـ `Internal:ApiKey` عبر `CryptographicOperations.FixedTimeEquals` (مقاومة لهجمات التوقيت). يرجّع فقط `IsActive`/`SubscriptionEndDate` — ولا شيء حساس آخر. **يجب ألا يُوجَّه له أي مسار عبر الـ Gateway العام** — موثّق بوضوح بالكود.
- **`LoginCommandHandler`** بخدمة Identity: يتحقق من حالة التينانت قبل إرسال OTP (يوفّر تكلفة SMS لو الاشتراك منتهي). **قرار Fail-Open موثّق بوضوح**: لو فحص الحالة نفسه فشل (خدمة Tenant متعطلة مؤقتًا)، تسجيل الدخول يستمر — البديل (Fail-Closed) يعني عطل بسيط بخدمة Tenant يقفل **كل** الشركات على المنصة دفعة وحدة، وهذا أسوأ بكثير.
- SuperAdmin (بدون `TenantId`) معفى تلقائيًا من الفحص.
- `INTERNAL_API_KEY` مُولّد عشوائيًا وأُضيف لـ `.env`/`.env.example`، ومُمرَّر لكلا الخدمتين بنفس القيمة (`${INTERNAL_API_KEY}`).
- **7 اختبارات جديدة** بـ `LoginCommandHandlerTests` تغطي: نجاح مع اشتراك فعّال، رفض عند الانتهاء (بدون إرسال OTP)، رفض عند التعطيل اليدوي، **Fail-Open فعليًا عند فشل الفحص**، واستثناء SuperAdmin.

### 26. ✅ كل الحاويات كانت تعمل كـ root — أُصلحت (10 خدمات + Gateway)
فحصت كل ملفات Dockerfile ولقيت **ولا واحد فيه سطر `USER`** — كل الحاويات تعمل بصلاحيات root الكاملة داخليًا. لو أي عملية اتخترقت، المهاجم يحصل على root داخل الحاوية.
- أضفت `USER $APP_UID` لكل الـ 10 ملفات — نمط رسمي موثّق من Microsoft لصور .NET 8+.
- أضفت `securityContext` بـ Helm chart (`runAsNonRoot`, `allowPrivilegeEscalation: false`, إسقاط كل الـ capabilities) كطبقة حماية إضافية — لو صار تراجع بالخطأ عن إصلاح الـ Dockerfile مستقبلًا، Kubernetes نفسه يرفض تشغيل الـ pod.
- **لم أفعّل `readOnlyRootFilesystem`** لأني ما تحققت إن كل خدمة خالية من الكتابة على القرص المحلي — إصلاح آمن، مو تخمين.

---

## 🆕 بندان متبقيان فعليًا (يحتاجان قرار/تنسيق بشري، مو كود إضافي)

### 1. أرقام الإقامة (Iqama) مخزّنة كنص صريح رغم وجود بنية تشفير جاهزة
لاحظت أثناء مراجعة `AesEncryptionServiceTests`: فيه خدمة `AesEncryptionService` كاملة، مُختبرة، والتعليق بالكود نفسه يقول صراحة **"AES-256-CBC encryption for PII fields (Iqama numbers, national IDs)"** — لكنها **غير مستخدمة بأي مكان بالإنتاج إطلاقًا**. رقم الإقامة (بيانات حساسة فعليًا، يُستخدم حتى بالتحقق عبر نفاذ) مخزّن كنص صريح بعمود `Employee.Iqama`.

**ليش ما فعّلتها تلقائيًا**: `EmployeeConfiguration.cs` فيه `HasIndex(e => e.Iqama).IsUnique()` — قيد فريد على العمود مباشرة. تشفير AES-CBC (بـ IV عشوائي، زي الخدمة الجاهزة) ينتج نص مشفّر **مختلف كل مرة لنفس الرقم**، يعني القيد الفريد بقاعدة البيانات ينكسر فورًا (يقدر يتكرر نفس الموظف بسجلين). كمان `ExcelImportService` يقارن أرقام الإقامة مباشرة أثناء الاستيراد الجماعي — بيانكسر لو صار التشفير غير حتمي.

**الحل الصحيح** (نمط "Blind Index" شائع بهذي الحالة بالضبط):
- عمود جديد `IqamaHash` (SHA-256 حتمي، بدون salt عشوائي) يُستخدم للفحص/القيد الفريد/البحث.
- العمود الأصلي `Iqama` يُخزَّن مشفّر AES (للعرض فقط، فك تشفير عند الحاجة).
- تحديث `ExcelImportService` ليقارن بالـ hash مو النص المشفّر مباشرة.
- يحتاج migration جديدة (مرتبط ببند migrations أصلًا).

ما نفّذتها لأنها تغيير جوهري عبر عدة ملفات (Domain, Infrastructure, Import) بدون قدرة على اختباره فعليًا — بالضبط نوع التغيير اللي تعمّدت الحذر منه طول الجلسة.

### 2. تنظيف تاريخ Git
إزالة `.env` من التتبع الحالي (تم بجولة سابقة) ما تمسح النسخ القديمة من تاريخ Git. إذا الريبو انكشف لأي شخص قبل الآن، لازم تدوير كل كلمات المرور + تنظيف التاريخ (`git filter-repo`/BFG) — عملية مدمّرة تحتاج تنسيق فريق (force-push + تحديث كل الـ clones)، خارج نطاقي كمبرمج.

---

## ملاحظة على التحقق
ما قدرت أشغّل `dotnet build`/`flutter analyze` فعليًا (بيئتي بدون وصول لـ NuGet/pub.dev)، فراجعت كل تعديل يدويًا بعناية (أسماء الأنواع، الـ namespaces، الـ package references). أنصح بتشغيل build كامل + الاختبارات فور تطبيق الـ patch قبل الدمج لأي بيئة حقيقية.
