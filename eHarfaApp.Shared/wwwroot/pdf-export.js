window.eHarfa = window.eHarfa || {};

// Hides the full-screen start-up photo (only the mobile app has it), after it
// was visible for at least minVisibleMs, with a short fade.
window.eHarfa.hideStartupScreen = (minVisibleMs) => {
    const screen = document.getElementById("startup-screen");
    if (!screen) return;

    const visibleFor = Date.now() - (window.eHarfaStartTime || 0);
    const wait = Math.max(0, (minVisibleMs || 0) - visibleFor);

    setTimeout(() => {
        screen.classList.add("startup-screen-hidden");
        setTimeout(() => screen.remove(), 450);
    }, wait);
};

// Song lists: the first rows are rendered at once, then the rest are added in the
// background, a few hundred at a time, until the whole list is there. Scrolling is
// then the phone's own native scrolling (fluid, with momentum), and the fast-scroll
// handle on the right can jump anywhere in the list.
window.eHarfa.initListPaging = (listElement, dotNetRef) => {
    if (!listElement || listElement.__eHarfaPaging) return;

    let generation = 0;
    let timer = 0;
    let disposed = false;

    const fillStep = (myGeneration) => {
        timer = 0;
        if (disposed || myGeneration !== generation) return;

        // A hidden list (e.g. "Toate cântările" while "Categorii" is shown): try again later.
        if (listElement.clientHeight === 0) {
            timer = setTimeout(() => fillStep(myGeneration), 400);
            return;
        }

        dotNetRef.invokeMethodAsync("ShowMoreSongs")
            .then((hasMore) => {
                if (hasMore && !disposed && myGeneration === generation) {
                    // A short pause between steps keeps every frame free for scrolling.
                    timer = setTimeout(() => fillStep(myGeneration), 40);
                }
            })
            .catch(() => { });
    };

    const restartFill = () => {
        generation++;
        if (timer) clearTimeout(timer);
        const myGeneration = generation;
        timer = setTimeout(() => fillStep(myGeneration), 60);
    };

    const fastScroll = window.eHarfa.createFastScroll(listElement);

    listElement.__eHarfaPaging = {
        restart: restartFill,
        dispose: () => {
            disposed = true;
            if (timer) clearTimeout(timer);
            fastScroll.dispose();
        }
    };

    restartFill();
};

// The first visible row and how much of it is scrolled out ({ row, offset }), so the
// list can be shown at the same place after a song was opened.
window.eHarfa.getListPosition = (listElement) => {
    const rows = listElement?.getElementsByClassName("song-item");
    if (!rows?.length) return null;

    const top = listElement.getBoundingClientRect().top;
    let low = 0;
    let high = rows.length - 1;
    while (low < high) {
        const middle = (low + high) >> 1;
        if (rows[middle].getBoundingClientRect().bottom > top) high = middle;
        else low = middle + 1;
    }

    return { row: low, offset: top - rows[low].getBoundingClientRect().top };
};

// New results: back to the top of the list (or to the remembered position, when coming
// back from a song), then render the rest in the background.
window.eHarfa.resetListPaging = (listElement, position) => {
    if (!listElement) return;

    const row = position && listElement.getElementsByClassName("song-item")[position.row];
    listElement.scrollTop = 0;
    if (row) {
        listElement.scrollTop = row.getBoundingClientRect().top
            - listElement.getBoundingClientRect().top + position.offset;
    }

    listElement.__eHarfaPaging?.restart();
};

window.eHarfa.disposeListPaging = (listElement) => {
    listElement?.__eHarfaPaging?.dispose();
    if (listElement) delete listElement.__eHarfaPaging;
};

// Fast-scroll handle (like the phone's contacts): a large handle on the right edge
// that can be dragged; while dragging, a bubble shows the first letter of the titles.
window.eHarfa.createFastScroll = (listElement) => {
    const host = listElement.parentElement;
    if (!host) return { dispose: () => { } };

    if (getComputedStyle(host).position === "static") host.style.position = "relative";
    listElement.classList.add("eharfa-no-native-scrollbar");

    const track = document.createElement("div");
    track.className = "eharfa-fastscroll";
    track.innerHTML = '<div class="eharfa-fastscroll-thumb"><span class="eharfa-fastscroll-bubble"></span></div>';
    host.appendChild(track);

    const thumb = track.firstElementChild;
    const bubble = thumb.firstElementChild;
    const thumbHeight = 52;

    let frame = 0;
    let hideTimer = 0;
    let dragging = false;
    let lastLetter = "";

    const maxScroll = () => Math.max(0, listElement.scrollHeight - listElement.clientHeight);

    const layout = () => {
        frame = 0;
        const height = listElement.clientHeight;
        const scrollable = height > 0 && maxScroll() > height; // only for lists longer than ~2 screens

        track.classList.toggle("available", scrollable);
        if (!scrollable) return;

        track.style.top = `${listElement.offsetTop}px`;
        track.style.height = `${height}px`;

        const ratio = listElement.scrollTop / maxScroll();
        thumb.style.transform = `translateY(${ratio * (height - thumbHeight)}px)`;

        if (dragging) updateBubble();
    };

    const scheduleLayout = () => {
        if (!frame) frame = requestAnimationFrame(layout);
    };

    const updateBubble = () => {
        const rect = listElement.getBoundingClientRect();
        const row = document.elementFromPoint(rect.left + 24, rect.top + 14)?.closest(".song-item");
        const letter = (row?.textContent || "").trim().charAt(0).toLocaleUpperCase("ro-RO");
        if (letter && letter !== lastLetter) {
            lastLetter = letter;
            bubble.textContent = letter;
        }
    };

    const show = () => {
        track.classList.add("visible");
        if (hideTimer) clearTimeout(hideTimer);
        if (!dragging) hideTimer = setTimeout(() => track.classList.remove("visible"), 1300);
    };

    const onScroll = () => {
        show();
        scheduleLayout();
    };

    const scrollToPointer = (clientY) => {
        const rect = track.getBoundingClientRect();
        const ratio = Math.min(1, Math.max(0, (clientY - rect.top - thumbHeight / 2) / (rect.height - thumbHeight)));
        listElement.scrollTop = ratio * maxScroll();
    };

    const onPointerDown = (event) => {
        if (!track.classList.contains("available")) return;
        event.preventDefault();
        dragging = true;
        lastLetter = "";
        track.classList.add("visible", "dragging");
        track.setPointerCapture?.(event.pointerId);
        scrollToPointer(event.clientY);
        updateBubble();
        if (navigator.vibrate) navigator.vibrate(5);
    };

    const onPointerMove = (event) => {
        if (!dragging) return;
        event.preventDefault();
        scrollToPointer(event.clientY);
    };

    const onPointerUp = (event) => {
        if (!dragging) return;
        dragging = false;
        track.classList.remove("dragging");
        track.releasePointerCapture?.(event.pointerId);
        show();
    };

    listElement.addEventListener("scroll", onScroll, { passive: true });
    track.addEventListener("pointerdown", onPointerDown);
    track.addEventListener("pointermove", onPointerMove);
    track.addEventListener("pointerup", onPointerUp);
    track.addEventListener("pointercancel", onPointerUp);

    // New rows, a new size of the screen (rotation, keyboard): place the handle again.
    const resizeObserver = typeof ResizeObserver !== "undefined" ? new ResizeObserver(scheduleLayout) : null;
    resizeObserver?.observe(listElement);
    const mutationObserver = new MutationObserver(scheduleLayout);
    mutationObserver.observe(listElement, { childList: true });

    scheduleLayout();

    return {
        dispose: () => {
            if (frame) cancelAnimationFrame(frame);
            if (hideTimer) clearTimeout(hideTimer);
            listElement.removeEventListener("scroll", onScroll);
            resizeObserver?.disconnect();
            mutationObserver.disconnect();
            track.remove();
        }
    };
};

// Full screen on a song: the header and the bottom bar are hidden by CSS
// (html.eharfa-fullscreen). In a browser the page also asks for real full screen.
window.eHarfa.setFullScreen = (fullScreen) => {
    const root = document.documentElement;
    root.classList.toggle("eharfa-fullscreen", !!fullScreen);

    try {
        if (fullScreen && root.requestFullscreen && !document.fullscreenElement) {
            root.requestFullscreen().catch(() => { });
        } else if (!fullScreen && document.fullscreenElement && document.exitFullscreen) {
            document.exitFullscreen().catch(() => { });
        }
    } catch {
        // Not supported (e.g. inside the phone app, where the system bars are hidden natively).
    }
};

window.eHarfa.navigateBack = (fallbackUrl) => {
    if (window.history.length > 1) {
        window.history.back();
        return;
    }

    window.location.assign(fallbackUrl);
};

window.eHarfa.copyToClipboard = async (text) => {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return true;
        }

        const textArea = document.createElement("textarea");
        textArea.value = text;
        textArea.setAttribute("readonly", "");
        textArea.style.position = "fixed";
        textArea.style.opacity = "0";
        document.body.appendChild(textArea);
        textArea.select();
        const copied = document.execCommand("copy");
        textArea.remove();
        return copied;
    } catch {
        return false;
    }
};

function base64ToBytes(base64Content) {
    const binary = atob(base64Content);
    const bytes = new Uint8Array(binary.length);

    for (let index = 0; index < binary.length; index += 1) {
        bytes[index] = binary.charCodeAt(index);
    }

    return bytes;
}

function downloadPdfBytes(fileName, bytes) {
    const blob = new Blob([bytes], { type: "application/pdf" });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = fileName;
    anchor.click();
    anchor.remove();
    URL.revokeObjectURL(url);
}

window.eHarfa.downloadPdfFromBase64 = (fileName, base64Content) => {
    downloadPdfBytes(fileName, base64ToBytes(base64Content));
};

// Shares the lyrics as plain text; where the browser cannot share, copies them.
window.eHarfa.shareSongText = async (title, text) => {
    if (navigator.share) {
        try {
            await navigator.share({ title, text });
            return "shared";
        } catch (error) {
            if (error && error.name === "AbortError") {
                return "cancelled";
            }
        }
    }

    return (await window.eHarfa.copyToClipboard(text)) ? "copied" : "failed";
};

window.eHarfa.shareSongPdf = async (fileName, base64Content, title) => {
    const bytes = base64ToBytes(base64Content);
    const file = new File([bytes], fileName, { type: "application/pdf" });

    if (navigator.canShare && navigator.canShare({ files: [file] })) {
        try {
            await navigator.share({ files: [file], title });
            return "shared";
        } catch (error) {
            if (error && error.name === "AbortError") {
                return "cancelled";
            }
            downloadPdfBytes(fileName, bytes);
            return "fallback";
        }
    }

    downloadPdfBytes(fileName, bytes);
    return "fallback";
};
