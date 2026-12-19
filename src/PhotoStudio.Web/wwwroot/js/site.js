// Abhi Kolekar Photography – shared front-end behaviour (public site + customer + admin)
(function () {
    "use strict";

    // Installable app (PWA)
    if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => { });

    // Preloader
    window.addEventListener("load", () => document.querySelector(".preloader")?.classList.add("hide"));

    // Navbar background on scroll + back-to-top button
    const nav = document.querySelector(".site-nav");
    const toTop = document.querySelector(".to-top");
    const onScroll = () => {
        const y = window.scrollY;
        nav?.classList.toggle("scrolled", y > 60);
        toTop?.classList.toggle("show", y > 500);
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    onScroll();
    toTop?.addEventListener("click", e => { e.preventDefault(); window.scrollTo({ top: 0, behavior: "smooth" }); });

    // Scroll animations
    if (window.AOS) AOS.init({ duration: 900, once: true, offset: 60 });

    // Lightbox for gallery images
    if (window.GLightbox) GLightbox({ selector: ".glightbox", touchNavigation: true, loop: true });

    // Toasts from TempData
    document.querySelectorAll(".toast").forEach(t => new bootstrap.Toast(t, { delay: 4500 }).show());

    // Animated counters
    const counters = document.querySelectorAll("[data-count]");
    if (counters.length && "IntersectionObserver" in window) {
        const io = new IntersectionObserver(entries => {
            entries.forEach(entry => {
                if (!entry.isIntersecting) return;
                const el = entry.target, target = parseFloat(el.dataset.count), decimals = (el.dataset.count.split(".")[1] || "").length;
                const start = performance.now(), duration = 1600;
                const tick = now => {
                    const p = Math.min((now - start) / duration, 1);
                    el.textContent = (target * (1 - Math.pow(1 - p, 3))).toFixed(decimals) + (el.dataset.suffix || "");
                    if (p < 1) requestAnimationFrame(tick);
                };
                requestAnimationFrame(tick);
                io.unobserve(el);
            });
        }, { threshold: .5 });
        counters.forEach(c => io.observe(c));
    }

    // Confirm dialog for destructive forms: <form data-confirm="Delete this?">
    // Optional data-confirm-ok="Yes, check out" replaces the red "Yes, delete" button with a neutral one.
    const modalEl = document.getElementById("confirmModal");
    if (modalEl) {
        const modal = new bootstrap.Modal(modalEl);
        const yes = modalEl.querySelector(".confirm-yes"), yesHtml = yes.innerHTML, yesClass = yes.className;
        let pendingForm = null;
        document.addEventListener("submit", e => {
            const form = e.target;
            if (!form.matches("form[data-confirm]") || form.dataset.confirmed) return;
            e.preventDefault();
            pendingForm = form;
            modalEl.querySelector(".confirm-text").textContent = form.dataset.confirm;
            yes.innerHTML = yesHtml;
            yes.className = yesClass;
            if (form.dataset.confirmOk) {
                yes.textContent = form.dataset.confirmOk;
                yes.className = "btn btn-gold confirm-yes";
            }
            modal.show();
        });
        yes.addEventListener("click", () => {
            if (!pendingForm) return;
            pendingForm.dataset.confirmed = "1";
            modal.hide();
            pendingForm.requestSubmit ? pendingForm.requestSubmit() : pendingForm.submit();
        });
    }

    // Image preview for single file inputs: <input type="file" data-preview="#imgId">
    document.querySelectorAll("input[type=file][data-preview]").forEach(input => {
        input.addEventListener("change", () => {
            const img = document.querySelector(input.dataset.preview);
            const file = input.files?.[0];
            if (img && file) { img.src = URL.createObjectURL(file); img.classList.remove("d-none"); }
        });
    });
})();
