document.addEventListener("DOMContentLoaded", () => {
    // Set Favicon
    if (!document.querySelector("link[rel*='icon']")) {
        const favicon = document.createElement("link");
        favicon.rel = "icon";
        favicon.href = "/images/logo.png";
        favicon.type = "image/png";
        document.head.appendChild(favicon);
    }

    // Ignore layout injection on the Login page
    if (window.location.pathname.toLowerCase().includes("login")) return;

    // Get user role
    let userRole = "User";
    const token = localStorage.getItem("appToken");
    if (token) {
        try {
            const payload = parseJwtToken(token);
            let rawRole = payload["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"] || payload.role || payload.Role || "User";
            userRole = Array.isArray(rawRole) ? rawRole[0] : rawRole;
            window.userHasSmartMotherAccess = payload["CanAccessSmartMother"] === "True";
        } catch (e) {}
    }

    const menuGroups = [
        {
            title: "الرئيسية",
            links: [
                { path: "/Dashboard.html", icon: "📊", text: "لوحة التحكم" },
                { path: "/ReportsCenter.html", icon: "🗂️", text: "مركز التقارير" },
                { path: "/Registration.html", icon: "💳", text: "التسجيل والاشتراكات" },
                { path: "/Renewals.html", icon: "📞", text: "تجديد الاشتراكات" }
            ]
        },
        {
            title: "شؤون الطلاب",
            links: [
                { path: "/StudentComprehensiveProfile.html", icon: "👤", text: "ملف الطالب الشامل" },
                { path: "/StudentManage.html", icon: "✏️", text: "الطلاب" },
                { path: "/ClassStudents.html", icon: "📋", text: "قوائم الفصول" },
                { path: "/AtRiskStudents.html", icon: "⚠️", text: "الطلاب المعرضين للخطر" },
                { path: "/IDCard.html", icon: "🪪", text: "الكارنيهات" },
                { path: "/UnregisteredStudents.html", icon: "📋", text: "الطلاب غير المسجلين" }
            ]
        },
        {
            title: "الحضور والأعذار",
            links: [
                (userRole !== "Servant") ? { path: "/AttendanceEntry.html", icon: "✓", text: "تسجيل الحضور" } : null,
                { path: "/AttendanceTrack.html", icon: "📅", text: "متابعة الحضور" },
                (userRole !== "Servant") ? { path: "/AttendanceDashboard.html", icon: "📊", text: "لوحة الغياب" } : null,
                { path: "/ConsecutiveAbsences.html", icon: "📉", text: "الغياب المتكرر" },
                (userRole !== "Servant") ? { path: "/Excuses.html", icon: "📝", text: "تقديم الأعذار" } : null
            ].filter(l => l !== null)
        },
        {
            title: "الشؤون الأكاديمية",
            links: [
                { path: "/SubjectGrades.html", icon: "✏️", text: "رصد الدرجات" },
                { path: "/GradesSheets.html", icon: "📄", text: "ورق رصد الدرجات" },
                { path: "/ReexamStudents.html", icon: "🔄", text: "طلاب امتحان الإعادة" },
                { path: "/GradesReview.html", icon: "📝", text: "مراجعة الدرجات" },
                { path: "/ClassResults.html", icon: "🏆", text: "النتائج" },
                { path: "/DeaconOrdinationReport.html", icon: "✝️", text: "المؤهلون للرسامة" },
                { path: "/SubjectDifficultyReport.html", icon: "📊", text: "صعوبات المواد والرسوب" },
                { path: "/AllResultsPrint.html", icon: "🖨️", text: "طباعة كل النتائج" },
                { path: "/TopStudentsPoster.html", icon: "🖼️", text: "بوستر الأوائل" },
                { path: "/AnnouncementsPoster.html", icon: "📢", text: "صانع الإعلانات" }
            ]
        }
    ];

    if (userRole === "Admin" || userRole === "admin" || userRole === "HeadSecretary" || window.userHasSmartMotherAccess) {
        menuGroups.push({
            title: "الأم الشاطرة",
            links: [
                { path: "/MothersDirectory.html", icon: "👩‍👧‍👦", text: "سجل الأمهات" },
                { path: "/MotherAttendance.html", icon: "📅", text: "غياب وحضور الأمهات" }
            ]
        });
    }

    if (userRole === "Admin" || userRole === "admin" || userRole === "HeadSecretary" || userRole === "Secretary" || userRole === "StageSupervisor") {
        menuGroups.push({
            title: "الإدارة والهيكل",
            links: [
                (userRole !== "Secretary") ? { path: "/SchoolHierarchy.html", icon: "🏢", text: "الهيكل الإداري والمدرسي" } : null,
                { path: "/ServantsDirectory.html", icon: "📖", text: "دليل الخدام" },
                { path: "/StaffAttendanceEntry.html", icon: "✓", text: "غياب الخدام" },
                { path: "/StaffPerformance.html", icon: "📊", text: "أداء الخدام" },
                { path: "/ServantsAttendanceReport.html", icon: "👨‍🏫", text: "انتظام والتزام الخدام" },
                { path: "/ManageRegistrations.html", icon: "📋", text: "إدارة التسجيلات" },
                { path: "/ArchiveRegistrations.html", icon: "🗄️", text: "أرشيف التسجيلات" },
                { path: "/FixOldClasses.html", icon: "🛠️", text: "إصلاح الفصول القديمة" },
                { path: "/Financial.html", icon: "💰", text: "المحاسبة المالية" },
                { path: "/DailyRevenue.html", icon: "📊", text: "تقرير التحصيل اليومي" },
                { path: "/FinancialExemptions.html", icon: "📉", text: "الإعفاءات المالية" },
                { path: "/UnpaidStudents.html", icon: "💰", text: "تقرير المديونين" },
                (userRole !== "Secretary") ? { path: "/ManageExcuses.html", icon: "⚙️", text: "إدارة الأعذار" } : null,
                { path: "/ExcusesReport.html", icon: "📝", text: "تقرير الأعذار" },
                { path: "/Siblings.html", icon: "👨‍👩‍👧‍👦", text: "إدارة الإخوة" },
                { path: "/StudentsStatus.html", icon: "📊", text: "حالة الطلاب" },
                { path: "/ClassesPerformance.html", icon: "📈", text: "أداء الفصول" },
                { path: "/AttendanceReport.html", icon: "📅", text: "تقرير الغياب" },
                { path: "/Statistics.html", icon: "📈", text: "الإحصائيات" }
            ].filter(l => l !== null)
        });

        if (userRole === "Admin" || userRole === "admin" || userRole === "HeadSecretary") {
            menuGroups.push({
                title: "النظام والأرشيف",
                links: [
                    { path: "/Archive.html", icon: "📦", text: "الأرشيف" },
                    { path: "/Permissions.html", icon: "🛡️", text: "الصلاحيات" },
                    { path: "/AuditLogs.html", icon: "📜", text: "سجل العمليات" },
                    { path: "/Settings.html", icon: "⚙️", text: "الإعدادات" }
                ]
            });
        }
    } else {
        menuGroups.push({
            title: "النظام",
            links: [
                { path: "/Statistics.html", icon: "📈", text: "الإحصائيات" },
                { path: "/Settings.html", icon: "⚙️", text: "الإعدادات" }
            ]
        });
    }

    const currentPath = window.location.pathname;
    
    // Flat links for finding page title
    const allLinks = menuGroups.flatMap(g => g.links);

    // Build Sidebar HTML
    let sidebarHtml = `
        <div class="sidebar-overlay" id="sidebarOverlay"></div>
        <div class="sidebar">
            <div class="sidebar-header" style="text-align:center; padding-top:20px; padding-bottom:10px;">
                <img src="/images/logo.png" alt="شعار المدرسة" style="max-width: 100px; border-radius: 50%; margin-bottom:10px; background-color: white; padding: 5px;">
                <h2 style="margin: 0; font-size: 1.2rem;">نظام ادارة المدرسة </h2>
            </div>
            <ul class="sidebar-menu">
                ${menuGroups.map(group => `
                    <li class="sidebar-category" style="padding: 15px 20px 5px; font-size: 11px; font-weight: bold; color: #94a3b8; text-transform: uppercase; letter-spacing: 0.5px;">
                        ${group.title}
                    </li>
                    ${group.links.map(link => `
                        <li>
                            <a href="${link.path}" class="${currentPath.toLowerCase().includes(link.path.toLowerCase()) ? 'active' : ''}">
                                <span style="margin-left: 10px; font-size: 1.1em;">${link.icon}</span> ${link.text}
                            </a>
                        </li>
                    `).join('')}
                `).join('')}
            </ul>
        </div>
    `;

    // Build Header HTML
    let pageTitle = allLinks.find(l => currentPath.toLowerCase().includes(l.path.toLowerCase()))?.text || "نظام المدارس";
    let headerHtml = `
        <header class="top-header">
            <div style="display: flex; align-items: center; gap: 15px;">
                <button id="sidebarToggle" style="background: none; border: none; font-size: 24px; cursor: pointer; color: var(--primary);">☰</button>
                <div class="page-title">${pageTitle}</div>
            </div>
            
            <div class="global-search-container" style="position: relative; flex: 1; max-width: 400px; margin: 0 20px;">
                <input type="text" id="globalSearchInput" placeholder="🔍 ابحث عن أي تقرير أو صفحة (مثال: غياب، ماليات)..." style="width: 100%; border-radius: 20px; padding: 10px 15px 10px 40px; border: 1px solid var(--border-color); background: #f8fafc; font-size: 14px;">
                <div id="globalSearchResults" style="display: none; position: absolute; top: 100%; right: 0; width: 100%; background: #fff; border: 1px solid var(--border-color); border-radius: 8px; box-shadow: 0 4px 12px rgba(0,0,0,0.1); z-index: 1001; max-height: 300px; overflow-y: auto; margin-top: 5px;"></div>
            </div>

            <div class="user-info">
                <span id="userNameDisplay">مرحباً بك</span>
                <button class="logout-btn" onclick="logout()">تسجيل خروج</button>
            </div>
        </header>
    `;

    // Extract current main content
    const existingContent = document.body.innerHTML;

    // Reconstruct Body
    document.body.innerHTML = `
        <div id="layout-wrapper">
            ${sidebarHtml}
            <div class="main-wrapper">
                ${headerHtml}
                <main>
                    ${existingContent}
                </main>
            </div>
        </div>
    `;

    // Bind logout function
    window.logout = function() {
        localStorage.removeItem("appToken");
        window.location.href = "/Login.html";
    };

    // Bind sidebar toggle function
    const toggleBtn = document.getElementById("sidebarToggle");
    const sidebar = document.querySelector(".sidebar");
    const mainWrapper = document.querySelector(".main-wrapper");
    const overlay = document.getElementById("sidebarOverlay");

    function toggleSidebar() {
        sidebar.classList.toggle("collapsed");
        mainWrapper.classList.toggle("expanded");
        if (overlay) {
            overlay.classList.toggle("active");
        }
    }

    if (toggleBtn && sidebar && mainWrapper) {
        toggleBtn.addEventListener("click", toggleSidebar);
    }
    
    if (overlay) {
        overlay.addEventListener("click", toggleSidebar);
    }

    // Bind Global Search
    const searchInput = document.getElementById("globalSearchInput");
    const searchResults = document.getElementById("globalSearchResults");
    if (searchInput && searchResults) {
        searchInput.addEventListener("input", function() {
            const query = this.value.toLowerCase().trim();
            if (query.length === 0) {
                searchResults.style.display = "none";
                return;
            }
            
            const matchedLinks = allLinks.filter(l => l && l.text.toLowerCase().includes(query));
            
            if (matchedLinks.length > 0) {
                searchResults.innerHTML = matchedLinks.map(l => `
                    <a href="${l.path}" style="display: block; padding: 10px 15px; text-decoration: none; color: var(--text-dark); border-bottom: 1px solid #f1f5f9; display: flex; align-items: center; gap: 10px;">
                        <span>${l.icon}</span> <span style="font-weight: 600;">${l.text}</span>
                    </a>
                `).join('');
                searchResults.style.display = "block";
            } else {
                searchResults.innerHTML = `<div style="padding: 10px 15px; color: var(--text-muted); text-align: center;">لا توجد نتائج مطابقة</div>`;
                searchResults.style.display = "block";
            }
        });

        // Hide search results when clicking outside
        document.addEventListener("click", function(e) {
            if (!searchInput.contains(e.target) && !searchResults.contains(e.target)) {
                searchResults.style.display = "none";
            }
        });
    }

    // Load user info
    const tokenData = localStorage.getItem("appToken");
    if (tokenData) {
        try {
            const claims = parseJwtToken(tokenData);
            const name = claims["http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name"] || claims.unique_name || claims.name || "مستخدم";
            let rawRole = claims["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"] || claims.role || claims.Role || "Secretary";
            const role = Array.isArray(rawRole) ? rawRole[0] : rawRole;
            const title = claims["Title"] || claims.title || "";
            
            let roleName = "السكرتارية";
            let roleColor = "#1e293b";
            let roleBg = "#e2e8f0";
            if (role === "Admin" || role === "admin") {
                roleName = "الناظر / إدارة";
                roleColor = "#991b1b";
                roleBg = "#fee2e2";
            } else if (role === "StageSupervisor") {
                roleName = "أمين مرحلة";
                roleColor = "#075985";
                roleBg = "#e0f2fe";
            } else if (role === "Servant") {
                roleName = "خادم";
                roleColor = "#166534";
                roleBg = "#dcfce7";
            } else if (role === "Secretary" || role === "User") {
                roleName = "السكرتارية";
                roleColor = "#6b21a8";
                roleBg = "#f3e8ff";
            }
            
            const displaySpan = document.getElementById("userNameDisplay");
            const titleBadge = title ? `<span style="font-size: 11px; background: #fef3c7; color: #92400e; padding: 2px 8px; border-radius: 6px; margin-right: 5px; font-weight: bold;">${title}</span>` : "";
            
            // Initial basic info
            displaySpan.innerHTML = `مرحباً، <strong>${name}</strong> <span style="font-size: 12px; background: ${roleBg}; color: ${roleColor}; padding: 2px 8px; border-radius: 6px; margin-right: 5px; font-weight: bold;">${roleName}</span> ${titleBadge}`;
            
            // Fetch classes to show what they are responsible for
            if (typeof fetchApi === 'function') {
                fetchApi('/users/me/classes').then(res => {
                    if (res && res.classes && res.classes.length > 0) {
                        let respText = "";
                        if (role === "Admin" || role === "admin") {
                            respText = "كل الفصول والمراحل";
                        } else {
                            // If they have many classes, maybe they are stage managers
                            const stages = [...new Set(res.classes.map(c => c.stage).filter(s => s))];
                            if (stages.length === 1 && res.classes.length > 2) {
                                respText = `مرحلة ${stages[0]}`;
                            } else {
                                respText = res.classes.map(c => c.name).join('، ');
                            }
                        }
                        
                        displaySpan.innerHTML += `<div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">المسؤولية: ${respText}</div>`;
                    }
                }).catch(e => console.error(e));
            }

        } catch(e) {
            console.error(e);
        }
    }
});

