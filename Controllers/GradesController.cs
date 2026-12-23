using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolSystemAPI.Data;
using SchoolSystemAPI.Models;
using SchoolSystemAPI.Services;

namespace SchoolSystemAPI.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class GradesController : ControllerBase
{
    private readonly IUnitOfWork _uow;
    private readonly IResultsService _resultsService;

    public GradesController(IUnitOfWork uow, IResultsService resultsService)
    {
        _uow = uow;
        _resultsService = resultsService;
    }

    [HttpGet("allowed-subjects")]
    public async Task<IActionResult> GetAllowedSubjects([FromQuery] int classId)
    {
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Secretary";
        var allSubjects = new[] { "ألحان", "قبطي", "أجبية", "مواد_متغيرة", "طقس" };
        
        if (role == "Admin" || role == "Secretary" || role == "StageSupervisor" || role == "User")
        {
            return Ok(allSubjects);
        }

        if (role == "Servant")
        {
            var userIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                var assignments = await _uow.ServantAssignments.FindAsync(sa => sa.UserId == userId && sa.ClassRoomId == classId);
                var assignedSubjects = assignments.Select(a => a.SubjectName).Distinct().ToList();
                return Ok(assignedSubjects);
            }
        }
        return Ok(new string[0]);
    }

    // 1. جلب درجات مادة معينة لتيرم معين (لصفحة GridView)
    [HttpGet("grid")]
    public async Task<IActionResult> GetGridData([FromQuery] int classId, [FromQuery] string term, [FromQuery] string subject, [FromQuery] string? academicYear)
    {
        if (!await IsUserAuthorizedForClassAndSubject(classId, subject))
        {
            return Forbid();
        }

        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(academicYear) ? academicYear : (appSettings?.AcademicYear ?? "2024/2025");

        var students = await _uow.Students.GetQueryable()
            .Where(s => s.Enrollments.Any(e => e.ClassRoomId == classId && e.AcademicYear == resolvedYear))
            .ToListAsync();
        var studentIds = students.Select(s => s.Id).ToList();

        var grades = (await _uow.StudentGrades
            .FindAsync(g => studentIds.Contains(g.StudentId) && g.AcademicYear == resolvedYear))
            .Where(g => NormalizeTerm(g.Term) == NormalizeTerm(term) && NormalizeSubject(g.SubjectName) == NormalizeSubject(subject))
            .ToList();

        var result = students.Select(s => new
        {
            id = s.Id,
            name = s.Name,
            exam = grades.FirstOrDefault(g => g.StudentId == s.Id)?.ExamScore ?? 0,
            attendance = grades.FirstOrDefault(g => g.StudentId == s.Id)?.AttendanceScore ?? 0,
            total = (grades.FirstOrDefault(g => g.StudentId == s.Id)?.ExamScore ?? 0) + 
                    (grades.FirstOrDefault(g => g.StudentId == s.Id)?.AttendanceScore ?? 0)
        }).OrderBy(s => s.name).ToList();

        return Ok(new { students = result });
    }

    // 2. تحديث درجة الامتحان (ExamScore) فقط لعدة طلاب معاً
    [HttpPost("grid/save")]
    public async Task<IActionResult> SaveGridUpdates([FromBody] SaveGridDto request)
    {
        if (!await IsUserAuthorizedForClassAndSubject(request.ClassId, request.Subject))
        {
            return StatusCode(403, new { success = false, message = "غير مصرح لك برصد درجات هذا الفصل والمادة" });
        }

        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(request.AcademicYear) ? request.AcademicYear : (appSettings?.AcademicYear ?? "2024/2025");

        var students = await _uow.Students.GetQueryable()
            .Where(s => s.Enrollments.Any(e => e.ClassRoomId == request.ClassId && e.AcademicYear == resolvedYear))
            .ToListAsync();
        var studentIds = students.Select(s => s.Id).ToList();

        var existingGrades = (await _uow.StudentGrades
            .FindAsync(g => studentIds.Contains(g.StudentId)))
            .Where(g => NormalizeTerm(g.Term) == NormalizeTerm(request.Term) && NormalizeSubject(g.SubjectName) == NormalizeSubject(request.Subject))
            .ToList();

        var normalizedTerm = NormalizeTerm(request.Term);
        var normalizedSubject = NormalizeSubject(request.Subject);

        var attendanceRecords = (await _uow.AttendanceRecords
            .FindAsync(a => studentIds.Contains(a.StudentId) && a.AcademicYear == resolvedYear))
            .Where(a => NormalizeTerm(a.Term) == normalizedTerm)
            .ToList();

        var classRoom = (await _uow.ClassRooms.FindAsync(c => c.Id == request.ClassId)).FirstOrDefault();
        var studentStage = classRoom?.Stage;

        int savedCount = 0;

        foreach (var update in request.Updates)
        {
            // منع إدخال درجة أكبر من 45 (درجة الامتحان العظمى)
            if (update.ExamScore > 45 || update.ExamScore < 0) continue;

            var attendanceScore = CalculateAttendanceScore(
                attendanceRecords, update.StudentId, resolvedYear, normalizedTerm, normalizedSubject, studentStage);

            var grade = existingGrades.FirstOrDefault(g => g.StudentId == update.StudentId && g.AcademicYear == resolvedYear)
                ?? existingGrades.FirstOrDefault(g => g.StudentId == update.StudentId);
            if (grade != null)
            {
                grade.ExamScore = update.ExamScore;
                grade.AcademicYear = resolvedYear;
                grade.AttendanceScore = attendanceScore;
                _uow.StudentGrades.Update(grade);
            }
            else
            {
                await _uow.StudentGrades.AddAsync(new StudentGrade
                {
                    StudentId = update.StudentId,
                    Term = request.Term,
                    SubjectName = request.Subject,
                    AcademicYear = resolvedYear,
                    ExamScore = update.ExamScore,
                    AttendanceScore = attendanceScore
                });
            }
            savedCount++;
        }

        await _uow.CompleteAsync();
        return Ok(new { success = true, message = $"تم تحديث {savedCount} درجة بنجاح" });
    }

    [HttpGet("class/{classId}/full")]
    public async Task<IActionResult> GetFullClassGrades(int classId, [FromQuery] string? term, [FromQuery] string? academicYear)
    {
        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(academicYear) ? academicYear : (appSettings?.AcademicYear ?? "2024/2025");

        var students = await _uow.Students.GetQueryable()
            .Where(s => s.Enrollments.Any(e => e.ClassRoomId == classId && e.AcademicYear == resolvedYear))
            .ToListAsync();
        var studentIds = students.Select(s => s.Id).ToList();
        var grades = await _uow.StudentGrades.FindAsync(g => studentIds.Contains(g.StudentId) && g.AcademicYear == resolvedYear);

        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Secretary";
        var classRoom = (await _uow.ClassRooms.FindAsync(c => c.Id == classId)).FirstOrDefault();
        string stage = classRoom?.Stage ?? "ابتدائي";
        bool isFourSubjects = stage.Contains("ابتدائي ب") || stage.Contains("إعدادي") || stage.Contains("اعدادي") || stage.Contains("كبار");
        var normalizedTerm = NormalizeTerm(term);
        
        List<string> subjects = new List<string> { "أجبية", "ألحان", "قبطي" };
        if (isFourSubjects)
        {
            if (normalizedTerm == "ت1") subjects.Add("طقس");
            else if (normalizedTerm == "ت2") subjects.Add("مواد متغيرة");
            else { subjects.Add("طقس"); subjects.Add("مواد متغيرة"); }
        }
        else
        {
            subjects.Add("طقس"); subjects.Add("مواد متغيرة");
        }

        if (role == "Servant")
        {
            var userIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                var assignments = await _uow.ServantAssignments.FindAsync(sa => sa.UserId == userId && sa.ClassRoomId == classId);
                subjects = assignments.Select(a => a.SubjectName).Distinct().ToList();
            }
            else
            {
                subjects.Clear();
            }
        }

        var result = students.Select(s =>
        {
            var studentGrades = grades.Where(g => g.StudentId == s.Id && (string.IsNullOrEmpty(normalizedTerm) || NormalizeTerm(g.Term) == normalizedTerm)).ToList();
            var subDict = new Dictionary<string, decimal>();
            decimal total = 0;

            foreach (var sub in subjects)
            {
                var normSub = NormalizeSubject(sub);
                var score = studentGrades.Where(g => NormalizeSubject(g.SubjectName) == normSub).Sum(g => g.ExamScore + g.AttendanceScore);
                subDict[sub] = score;
                total += score;
            }

            return new
            {
                id = s.Id,
                name = s.Name,
                subjects = subDict,
                total = total
            };
        }).OrderBy(s => s.name).ToList();

        return Ok(new { success = true, subjects = subjects, students = result });
    }

    [HttpPost("saveAll")]
    public async Task<IActionResult> SaveAllGrades([FromBody] SaveAllGradesDto request)
    {
        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(request.AcademicYear) ? request.AcademicYear : (appSettings?.AcademicYear ?? "2024/2025");

        var students = await _uow.Students.GetQueryable()
            .Where(s => s.Enrollments.Any(e => e.ClassRoomId == request.ClassId && e.AcademicYear == resolvedYear))
            .ToListAsync();
        var studentIds = students.Select(s => s.Id).ToList();
        var grades = (await _uow.StudentGrades.FindAsync(g => studentIds.Contains(g.StudentId))).ToList();

        int savedCount = 0;
        var normalizedTerm = NormalizeTerm(request.Term);

        var attendanceRecords = (await _uow.AttendanceRecords
            .FindAsync(a => studentIds.Contains(a.StudentId) && a.AcademicYear == resolvedYear))
            .Where(a => NormalizeTerm(a.Term) == normalizedTerm)
            .ToList();

        var classRoom = (await _uow.ClassRooms.FindAsync(c => c.Id == request.ClassId)).FirstOrDefault();
        var studentStage = classRoom?.Stage;

        foreach (var (studentId, subjectsDict) in request.Updates)
        {
            foreach (var (subject, score) in subjectsDict)
            {
                var normSub = NormalizeSubject(subject);
                var attendanceScore = CalculateAttendanceScore(
                    attendanceRecords, studentId, resolvedYear, normalizedTerm, normSub, studentStage);

                var grade = grades.FirstOrDefault(g => g.StudentId == studentId && NormalizeSubject(g.SubjectName) == normSub && NormalizeTerm(g.Term) == normalizedTerm && g.AcademicYear == resolvedYear)
                    ?? grades.FirstOrDefault(g => g.StudentId == studentId && NormalizeSubject(g.SubjectName) == normSub && NormalizeTerm(g.Term) == normalizedTerm);
                
                if (grade != null)
                {
                    grade.ExamScore = score;
                    grade.AcademicYear = resolvedYear;
                    grade.AttendanceScore = attendanceScore;
                    _uow.StudentGrades.Update(grade);
                }
                else
                {
                    grade = new StudentGrade
                    {
                        StudentId = studentId,
                        SubjectName = subject,
                        Term = request.Term,
                        AcademicYear = resolvedYear,
                        ExamScore = score,
                        AttendanceScore = attendanceScore
                    };
                    await _uow.StudentGrades.AddAsync(grade);
                    grades.Add(grade);
                }
                savedCount++;
            }
        }

        await _uow.CompleteAsync();
        return Ok(new { success = true, message = $"تم حفظ {savedCount} تعديل بنجاح" });
    }

    // 2.5. جلب بيانات ورق رصد الدرجات للطباعة (مرصود به الغياب ومجهز للطباعة)
    [HttpGet("print-sheets")]
    public async Task<IActionResult> GetPrintSheets(
        [FromQuery] string? stage,
        [FromQuery] int? classId,
        [FromQuery] string? subject,
        [FromQuery] string? term,
        [FromQuery] string? academicYear)
    {
        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(academicYear) ? academicYear : (appSettings?.AcademicYear ?? "2024/2025");
        var resolvedTermRaw = !string.IsNullOrEmpty(term) ? term : (appSettings?.CurrentTerm ?? "1");
        var normalizedTerm = NormalizeTerm(resolvedTermRaw);

        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Secretary";
        var userIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        int.TryParse(userIdStr, out int userId);

        var allClasses = (await _uow.ClassRooms.FindAsync(c => true)).ToList();
        List<ServantAssignment> servantAssignments = new();

        if (role == "StageSupervisor")
        {
            var stageAccess = User.FindFirst("StageAccess")?.Value?.Trim();
            allClasses = allClasses
                .Where(c => (c.Stage ?? "").Trim().Equals(stageAccess, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        else if (role == "Servant")
        {
            servantAssignments = (await _uow.ServantAssignments.FindAsync(sa => sa.UserId == userId)).ToList();
            var assignedClassIds = servantAssignments.Select(sa => sa.ClassRoomId).Distinct().ToHashSet();
            allClasses = allClasses.Where(c => assignedClassIds.Contains(c.Id)).ToList();
        }
        else if (role != "Admin" && role != "HeadSecretary" && role != "Secretary" && role != "User")
        {
            return Forbid();
        }

        if (!string.IsNullOrWhiteSpace(stage))
        {
            allClasses = allClasses
                .Where(c => (c.Stage ?? "").Trim().Equals(stage.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (classId.HasValue && classId.Value > 0)
        {
            allClasses = allClasses.Where(c => c.Id == classId.Value).ToList();
        }

        allClasses = allClasses
            .OrderBy(c => c.Stage)
            .ThenBy(c => c.Name)
            .ToList();

        var targetClassIds = allClasses.Select(c => c.Id).ToList();
        if (targetClassIds.Count == 0)
        {
            return Ok(new { success = true, academicYear = resolvedYear, term = normalizedTerm, sheets = new List<object>() });
        }

        var studentsWithClasses = await _uow.Students.GetQueryable()
            .Where(s => s.Enrollments.Any(e => targetClassIds.Contains(e.ClassRoomId) && e.AcademicYear == resolvedYear))
            .Select(s => new
            {
                s.Id,
                s.Name,
                ClassIds = s.Enrollments
                    .Where(e => targetClassIds.Contains(e.ClassRoomId) && e.AcademicYear == resolvedYear)
                    .Select(e => e.ClassRoomId)
                    .ToList()
            })
            .ToListAsync();

        var allStudentIds = studentsWithClasses.Select(s => s.Id).Distinct().ToList();
        var attendanceRecords = (await _uow.AttendanceRecords
            .FindAsync(a => allStudentIds.Contains(a.StudentId) && a.AcademicYear == resolvedYear))
            .Where(a => NormalizeTerm(a.Term) == normalizedTerm)
            .ToList();

        var sheets = new List<object>();

        foreach (var cls in allClasses)
        {
            string clsStage = cls.Stage ?? "ابتدائي";
            bool isFourSubjects = clsStage.Contains("ابتدائي ب") || clsStage.Contains("إعدادي") || clsStage.Contains("اعدادي") || clsStage.Contains("كبار");

            List<string> subjects = new List<string> { "أجبية", "ألحان", "قبطي" };
            if (isFourSubjects)
            {
                if (normalizedTerm == "ت1") subjects.Add("طقس");
                else if (normalizedTerm == "ت2") subjects.Add("مواد متغيرة");
                else { subjects.Add("طقس"); subjects.Add("مواد متغيرة"); }
            }
            else
            {
                subjects.Add("طقس");
                subjects.Add("مواد متغيرة");
            }

            if (role == "Servant")
            {
                subjects = servantAssignments
                    .Where(sa => sa.ClassRoomId == cls.Id)
                    .Select(sa => sa.SubjectName.Replace("_", " "))
                    .Distinct()
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(subject))
            {
                var normFilter = NormalizeSubject(subject);
                subjects = subjects.Where(s => NormalizeSubject(s) == normFilter).ToList();
                // Allow explicit subject selection for non-servants even if not in default list
                if (subjects.Count == 0 && role != "Servant")
                {
                    subjects.Add(subject.Replace("_", " "));
                }
            }

            var classStudents = studentsWithClasses
                .Where(s => s.ClassIds.Contains(cls.Id))
                .OrderBy(s => s.Name)
                .ToList();

            foreach (var sub in subjects)
            {
                var normSub = NormalizeSubject(sub);
                var studentRows = classStudents.Select(s => new
                {
                    id = s.Id,
                    name = s.Name,
                    attendanceScore = CalculateAttendanceScore(
                        attendanceRecords, s.Id, resolvedYear, normalizedTerm, normSub, cls.Stage)
                }).ToList();

                sheets.Add(new
                {
                    classId = cls.Id,
                    className = cls.Name,
                    stage = cls.Stage ?? "",
                    academicYear = resolvedYear,
                    term = normalizedTerm,
                    subject = sub,
                    totalStudents = studentRows.Count,
                    students = studentRows
                });
            }
        }

        return Ok(new
        {
            success = true,
            academicYear = resolvedYear,
            term = normalizedTerm,
            sheets
        });
    }

    // 2.6. جلب الطلاب الحاصلين على أقل من 50% (أقل من 25 من 50) لامتحان الإعادة
    [HttpGet("reexam-students")]
    public async Task<IActionResult> GetReexamStudents(
        [FromQuery] string? academicYear,
        [FromQuery] string? term,
        [FromQuery] string? subject,
        [FromQuery] string? stage,
        [FromQuery] int? classId,
        [FromQuery] string? examStatus = "all")
    {
        var appSettings = (await _uow.AppSettings.FindAsync(s => true)).FirstOrDefault();
        var resolvedYear = !string.IsNullOrEmpty(academicYear) ? academicYear : (appSettings?.AcademicYear ?? "2024/2025");
        var resolvedTermRaw = !string.IsNullOrEmpty(term) ? term : (appSettings?.CurrentTerm ?? "1");
        var normalizedTerm = NormalizeTerm(resolvedTermRaw);

        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Secretary";
        var userIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        int.TryParse(userIdStr, out int userId);

        var allClasses = (await _uow.ClassRooms.FindAsync(c => true)).ToList();
        List<ServantAssignment> servantAssignments = new();

        if (role == "StageSupervisor")
        {
            var stageAccess = User.FindFirst("StageAccess")?.Value?.Trim();
            allClasses = allClasses
                .Where(c => (c.Stage ?? "").Trim().Equals(stageAccess, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        else if (role == "Servant")
        {
            servantAssignments = (await _uow.ServantAssignments.FindAsync(sa => sa.UserId == userId)).ToList();
            var assignedClassIds = servantAssignments.Select(sa => sa.ClassRoomId).Distinct().ToHashSet();
            allClasses = allClasses.Where(c => assignedClassIds.Contains(c.Id)).ToList();
        }
        else if (role != "Admin" && role != "HeadSecretary" && role != "Secretary" && role != "User")
        {
            return Forbid();
        }

        if (!string.IsNullOrWhiteSpace(stage))
        {
            allClasses = allClasses
                .Where(c => (c.Stage ?? "").Trim().Equals(stage.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (classId.HasValue && classId.Value > 0)
        {
            allClasses = allClasses.Where(c => c.Id == classId.Value).ToList();
        }

        var targetClassIds = allClasses.Select(c => c.Id).ToHashSet();
        if (targetClassIds.Count == 0)
        {
            return Ok(new { success = true, academicYear = resolvedYear, term = normalizedTerm, totalCount = 0, students = new List<object>() });
        }

        var enrolledStudents = await _uow.Students.GetQueryable()
            .Include(s => s.Enrollments)
                .ThenInclude(e => e.ClassRoom)
            .Where(s => s.Enrollments.Any(e => targetClassIds.Contains(e.ClassRoomId) && e.AcademicYear == resolvedYear))
            .ToListAsync();

        var studentIds = enrolledStudents.Select(s => s.Id).ToList();

        var allGrades = (await _uow.StudentGrades
            .FindAsync(g => studentIds.Contains(g.StudentId) && g.AcademicYear == resolvedYear))
            .Where(g => NormalizeTerm(g.Term) == normalizedTerm)
            .ToList();

        var attendanceRecords = (await _uow.AttendanceRecords
            .FindAsync(a => studentIds.Contains(a.StudentId) && a.AcademicYear == resolvedYear))
            .Where(a => NormalizeTerm(a.Term) == normalizedTerm)
            .ToList();

        var studentMap = new Dictionary<int, ReexamStudentGroup>();

        foreach (var student in enrolledStudents)
        {
            var enrollment = student.Enrollments
                .FirstOrDefault(e => e.AcademicYear == resolvedYear && targetClassIds.Contains(e.ClassRoomId));
            var cls = enrollment?.ClassRoom;
            if (cls == null) continue;

            string clsStage = cls.Stage ?? "ابتدائي";
            bool isFourSubjects = clsStage.Contains("ابتدائي ب") || clsStage.Contains("إعدادي") || clsStage.Contains("اعدادي") || clsStage.Contains("كبار");

            List<string> subjects = new List<string> { "أجبية", "ألحان", "قبطي" };
            if (isFourSubjects)
            {
                if (normalizedTerm == "ت1") subjects.Add("طقس");
                else if (normalizedTerm == "ت2") subjects.Add("مواد متغيرة");
                else { subjects.Add("طقس"); subjects.Add("مواد متغيرة"); }
            }
            else
            {
                subjects.Add("طقس");
                subjects.Add("مواد متغيرة");
            }

            if (role == "Servant")
            {
                subjects = servantAssignments
                    .Where(sa => sa.ClassRoomId == cls.Id)
                    .Select(sa => sa.SubjectName.Replace("_", " "))
                    .Distinct()
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(subject))
            {
                var normFilter = NormalizeSubject(subject);
                subjects = subjects.Where(sub => NormalizeSubject(sub) == normFilter).ToList();
            }

            var studentGrades = allGrades.Where(g => g.StudentId == student.Id).ToList();

            foreach (var sub in subjects)
            {
                var normSub = NormalizeSubject(sub);
                var gradeRow = studentGrades.FirstOrDefault(g => NormalizeSubject(g.SubjectName) == normSub);

                decimal examScore = gradeRow?.ExamScore ?? 0m;
                decimal attendanceScore = gradeRow != null
                    ? gradeRow.AttendanceScore
                    : CalculateAttendanceScore(attendanceRecords, student.Id, resolvedYear, normalizedTerm, normSub, cls.Stage);

                decimal totalScore = examScore + attendanceScore;
                if (totalScore >= 25m) continue;

                bool attendedExam = examScore > 1m;
                if (examStatus == "examined" && !attendedExam) continue;
                if (examStatus == "absent" && attendedExam) continue;

                if (!studentMap.TryGetValue(student.Id, out var group))
                {
                    var (phone, hasWhatsapp) = ExtractPrimaryPhone(student.PhonesJson);
                    group = new ReexamStudentGroup
                    {
                        StudentId = student.Id,
                        StudentName = student.Name,
                        Stage = clsStage,
                        ClassId = cls.Id,
                        ClassName = cls.Name,
                        Phone = phone,
                        HasWhatsapp = hasWhatsapp
                    };
                    studentMap[student.Id] = group;
                }

                string statusLabel = attendedExam ? "امتحن (أقل من 50%)" : "لم يحضر الامتحان";

                group.Subjects.Add(new ReexamSubjectItem
                {
                    Subject = sub,
                    ExamScore = examScore,
                    AttendanceScore = attendanceScore,
                    TotalScore = totalScore,
                    Percentage = Math.Round((totalScore / 50m) * 100m, 1),
                    AttendedExam = attendedExam,
                    StatusLabel = statusLabel
                });
            }
        }

        var ordered = studentMap.Values
            .OrderBy(r => r.Stage)
            .ThenBy(r => r.ClassName)
            .ThenBy(r => r.StudentName)
            .Select(r => new
            {
                studentId = r.StudentId,
                studentName = r.StudentName,
                stage = r.Stage,
                classId = r.ClassId,
                className = r.ClassName,
                phone = r.Phone,
                hasWhatsapp = r.HasWhatsapp,
                subjectsText = string.Join("، ", r.Subjects.Select(s => s.Subject)),
                subjects = r.Subjects.Select(s => new
                {
                    subject = s.Subject,
                    examScore = s.ExamScore,
                    attendanceScore = s.AttendanceScore,
                    totalScore = s.TotalScore,
                    percentage = s.Percentage,
                    attendedExam = s.AttendedExam,
                    statusLabel = s.StatusLabel
                }).ToList()
            })
            .ToList();

        return Ok(new
        {
            success = true,
            academicYear = resolvedYear,
            term = normalizedTerm,
            totalCount = ordered.Count,
            students = ordered
        });
    }

    private sealed class ReexamStudentGroup
    {
        public int StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string Stage { get; set; } = string.Empty;
        public int ClassId { get; set; }
        public string ClassName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public bool HasWhatsapp { get; set; }
        public List<ReexamSubjectItem> Subjects { get; set; } = new();
    }

    private sealed class ReexamSubjectItem
    {
        public string Subject { get; set; } = string.Empty;
        public decimal ExamScore { get; set; }
        public decimal AttendanceScore { get; set; }
        public decimal TotalScore { get; set; }
        public decimal Percentage { get; set; }
        public bool AttendedExam { get; set; }
        public string StatusLabel { get; set; } = string.Empty;
    }

    private static (string phone, bool hasWhatsapp) ExtractPrimaryPhone(string? phonesJson)
    {
        if (string.IsNullOrWhiteSpace(phonesJson) || phonesJson == "[]")
            return ("", false);

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(phonesJson);
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind == System.Text.Json.JsonValueKind.Object)
                    {
                        var num = item.TryGetProperty("number", out var nProp) ? nProp.GetString() ?? "" : "";
                        var wa = item.TryGetProperty("whatsapp", out var wProp) && wProp.ValueKind == System.Text.Json.JsonValueKind.True;
                        if (!string.IsNullOrWhiteSpace(num))
                            return (num.Trim(), wa);
                    }
                    else if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var num = item.GetString() ?? "";
                        if (!string.IsNullOrWhiteSpace(num))
                            return (num.Trim(), false);
                    }
                }
            }
        }
        catch
        {
            // Fallback if stored as plain string
            return (phonesJson.Trim(), false);
        }

        return ("", false);
    }

    private async Task<bool> IsUserAuthorizedForClassAndSubject(int classId, string subject)
    {
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Secretary";
        if (role == "Admin" || role == "Secretary" || role == "User") return true;

        if (role == "StageSupervisor")
        {
            var stageAccess = User.FindFirst("StageAccess")?.Value;
            var classroom = (await _uow.ClassRooms.FindAsync(c => c.Id == classId)).FirstOrDefault();
            return classroom != null && (classroom.Stage ?? "").Trim().Equals(stageAccess?.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        if (role == "Servant")
        {
            var userIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdStr, out int userId))
            {
                var normSub = NormalizeSubject(subject);
                var assignments = await _uow.ServantAssignments.FindAsync(sa => 
                    sa.UserId == userId && sa.ClassRoomId == classId);
                return assignments.Any(sa => NormalizeSubject(sa.SubjectName) == normSub);
            }
        }

        return false;
    }

    private static decimal CalculateAttendanceScore(
        IEnumerable<AttendanceRecord> attendanceRecords,
        int studentId,
        string academicYear,
        string normalizedTerm,
        string normalizedSubject,
        string? studentStage)
    {
        if (academicYear == "2025/2026" && studentStage == "ابتدائي ب")
        {
            if ((normalizedSubject == "طقس" && normalizedTerm == "ت2") ||
                (normalizedSubject == "مواد متغيرة" && normalizedTerm == "ت1"))
            {
                return 0;
            }
        }

        if (studentStage == "ابتدائي أ" && normalizedSubject == "مواد متغيرة")
        {
            return 0;
        }

        var presentCount = attendanceRecords.Count(a =>
            a.StudentId == studentId && (a.Status == "Present" || a.IsExcused));
        return Math.Min(10, presentCount) * 0.5m;
    }

    private static string NormalizeSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject)) return string.Empty;
        return subject.Trim()
            .Replace("أ", "ا")
            .Replace("إ", "ا")
            .Replace("آ", "ا")
            .Replace("_", " ");
    }

    private static string NormalizeTerm(string? term)
    {
        if (string.IsNullOrWhiteSpace(term)) return string.Empty;
        var t = term.Trim();
        if (t == "1" || t == "ت1") return "ت1";
        if (t == "2" || t == "ت2") return "ت2";
        return t;
    }
}

public class SaveGridDto
{
    public int ClassId { get; set; }
    public string Term { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string? AcademicYear { get; set; }
    public List<GradeUpdateDto> Updates { get; set; } = new();
}

public class GradeUpdateDto
{
    public int StudentId { get; set; }
    public decimal ExamScore { get; set; }
}

public class SaveAllGradesDto
{
    public int ClassId { get; set; }
    public string Term { get; set; } = string.Empty;
    public string? AcademicYear { get; set; }
    public Dictionary<int, Dictionary<string, decimal>> Updates { get; set; } = new();
}

