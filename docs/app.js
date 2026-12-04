(() => {
    const repo = "chenwei1993/Winisland";
    const fallbackVersion = "1.5.0";

    // ── Latest release ────────────────────────────────────────────────
    const versionHero = document.getElementById("version-hero");
    const versionMain = document.getElementById("version-main");
    const downloadHero = document.getElementById("download-hero");
    const downloadMain = document.getElementById("download-main");
    const downloadMirror = document.getElementById("download-mirror");
    const downloadMirrorMain = document.getElementById("download-mirror-main");
    const downloadSize = document.getElementById("download-size");

    function mirrorUrl(url) {
        return /^https:\/\/github\.com\//i.test(url) ? `https://gh-proxy.com/${url}` : url;
    }

    async function loadLatestRelease() {
        try {
            const response = await fetch(`https://api.github.com/repos/${repo}/releases/latest`, {
                headers: { Accept: "application/vnd.github+json" }
            });
            if (!response.ok) return;
            const release = await response.json();
            const tag = (release.tag_name || "").replace(/^v/, "");
            if (tag) {
                if (versionHero) versionHero.textContent = tag;
                if (versionMain) versionMain.textContent = tag;
            }

            const exe = (release.assets || []).find((asset) =>
                /^WinIsland\.exe$/i.test(asset.name || ""));
            const url = exe?.browser_download_url || release.html_url;
            if (url) {
                if (downloadHero) downloadHero.href = url;
                if (downloadMain) downloadMain.href = url;
                const mirrored = mirrorUrl(url);
                if (downloadMirror) downloadMirror.href = mirrored;
                if (downloadMirrorMain) downloadMirrorMain.href = mirrored;
            }

            if (exe?.size && downloadSize) {
                downloadSize.textContent = `约 ${(exe.size / 1024 / 1024).toFixed(1)} MB`;
            }
        } catch {
            // Keep the static fallback pointing at the releases page.
        }
    }

    if (versionHero && !versionHero.textContent.trim()) versionHero.textContent = fallbackVersion;
    if (versionMain && !versionMain.textContent.trim()) versionMain.textContent = fallbackVersion;
    loadLatestRelease();

    // ── Screenshot tabs ───────────────────────────────────────────────
    const shots = {
        overview: {
            src: "assets/v150-overview.png",
            alt: "WinIsland 1.5 总览页面",
            caption: "媒体封面、真实音频频谱、播放控制、耳机电量与快捷入口，一页掌握。"
        },
        nowplaying: {
            src: "assets/v150-nowplaying.png",
            alt: "WinIsland 1.5 正在播放页面",
            caption: "大封面、歌曲信息、进度、播放控制、音量与实时音频频谱。"
        },
        system: {
            src: "assets/v150-system.png",
            alt: "WinIsland 的系统状态、音量和耳机控制面板",
            caption: "CPU、内存、网络、音量、亮度与耳机控制，一页看完。"
        },
        usage: {
            src: "assets/v150-usage.png",
            alt: "WinIsland 的 AI 用量面板",
            caption: "按平台顺序展示额度，接近上限时自动提醒。"
        },
        calendar: {
            src: "assets/v150-calendar.png",
            alt: "WinIsland 的日历面板",
            caption: "月视图、今日高亮，以及实时时钟与周数。"
        },
        settings: {
            src: "assets/v150-settings.png",
            alt: "WinIsland 的设置面板",
            caption: "小 / 中 / 大字号全局同步，以及窗口避让、开机自启与剪贴板开关。"
        },
        launcher: {
            src: "assets/v150-launcher.png",
            alt: "WinIsland 的功能启动器",
            caption: "九个核心入口集中在一页，快速进入播放、计时、系统、用量、剪贴板与设置。"
        },
        ai: {
            src: "assets/shot-ai.png",
            alt: "WinIsland 的 AI 用量配置窗口",
            caption: "每个平台单独配置 Key、显示顺序与刷新间隔，Key 本地加密。"
        }
    };

    const screenImage = document.getElementById("screen-image");
    const screenCaption = document.getElementById("screen-caption");
    const tabs = Array.from(document.querySelectorAll(".tab"));

    function selectShot(key) {
        const shot = shots[key];
        if (!shot || !screenImage) return;
        screenImage.src = shot.src;
        screenImage.alt = shot.alt;
        screenImage.classList.toggle("portrait", key === "ai");
        if (screenCaption) screenCaption.textContent = shot.caption;
        tabs.forEach((tab) => {
            const active = tab.dataset.shot === key;
            tab.classList.toggle("active", active);
            tab.setAttribute("aria-selected", active ? "true" : "false");
        });
    }

    tabs.forEach((tab) => {
        tab.addEventListener("click", () => selectShot(tab.dataset.shot));
    });

    // ── Lightbox ──────────────────────────────────────────────────────
    const lightbox = document.getElementById("lightbox");
    const lightboxImage = document.getElementById("lightbox-image");
    const lightboxClose = document.querySelector(".lightbox-close");

    function openLightbox(src, alt) {
        if (!lightbox || !lightboxImage) return;
        lightboxImage.src = src;
        lightboxImage.alt = alt || "";
        lightbox.hidden = false;
        document.body.style.overflow = "hidden";
    }

    function closeLightbox() {
        if (!lightbox || !lightboxImage) return;
        lightbox.hidden = true;
        lightboxImage.src = "";
        document.body.style.overflow = "";
    }

    document.querySelectorAll(".screen-stage .shot, .hero-frame .shot").forEach((image) => {
        image.style.cursor = "zoom-in";
        image.addEventListener("click", () => openLightbox(image.src, image.alt));
    });

    lightboxClose?.addEventListener("click", closeLightbox);
    lightbox?.addEventListener("click", (event) => {
        if (event.target === lightbox) closeLightbox();
    });

    // ── Mobile navigation ─────────────────────────────────────────────
    const nav = document.querySelector(".nav");
    const menuButton = document.querySelector(".menu-button");

    menuButton?.addEventListener("click", () => {
        const open = nav.classList.toggle("menu-open");
        menuButton.setAttribute("aria-expanded", open ? "true" : "false");
    });

    document.querySelectorAll(".nav-links a").forEach((link) => {
        link.addEventListener("click", () => {
            nav?.classList.remove("menu-open");
            menuButton?.setAttribute("aria-expanded", "false");
        });
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            closeLightbox();
            nav?.classList.remove("menu-open");
            menuButton?.setAttribute("aria-expanded", "false");
        }
    });

    // ── Misc ──────────────────────────────────────────────────────────
    const year = document.getElementById("year");
    if (year) year.textContent = String(new Date().getFullYear());
})();
