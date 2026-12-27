window.eHarfa = window.eHarfa || {};

// The labels in places of a fixed size (the header, the switches, the font size buttons) grow
// with the text size of the phone only up to 130%, more would be cut off: see --label-fit in
// the CSS files. The lyrics and the lists always follow the phone.
(() => {
    const maxLabelScale = 1.3;
    const probe = document.createElement("span");
    probe.style.cssText = "position:absolute;visibility:hidden;font-size:100px";
    document.body.append(probe);
    // The web view already includes the phone's text size in the computed size.
    const textScale = parseFloat(getComputedStyle(probe).fontSize) / 100 || 1;
    probe.remove();
    document.documentElement.style.setProperty("--label-fit", Math.min(1, maxLabelScale / textScale));
})();

// The clean-up of each song page, by class name. Kept here and not on the element:
// when the page closes, the element is often already gone from the document, but the
// tap handlers sit on the main content area, which stays.
window.eHarfa.songGestureCleanups = window.eHarfa.songGestureCleanups || {};

window.eHarfa.initSongGestures = (className, textToCopy, dotNetRef) => {
    const el = document.querySelector(`.${className}`);
    if (!el) return;

    window.eHarfa.disposeSongGestures(className);

    const minFontSize = 0.7;
    const maxFontSize = 2.5;
    // Swipe from left to right on the lyrics goes back to the list. The lyrics follow
    // the finger and an arrow grows on the left edge, so the gesture is visible.
    const swipeBackMinDistance = 90;
    const swipeLockDistance = 10;
    const rootFontSize = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    let pinchStartDistance = 0;
    let pinchStartFontSize = 1;
    let lastReportedFontSize = 1;
    let animationFrame = 0;
    let pendingFontSize = 1;
    let longPressStart = null;
    // null = not decided yet, true = horizontal swipe back, false = normal scrolling.
    let swiping = null;
    let swipeArmed = false;

    const indicator = document.createElement("div");
    indicator.className = "eharfa-swipe-back";
    indicator.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15.4 4.6 8 12l7.4 7.4" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';
    document.body.appendChild(indicator);

    const showSwipe = (deltaX) => {
        const distance = Math.max(0, deltaX);
        const progress = Math.min(1, distance / swipeBackMinDistance);
        const armed = progress >= 1;

        el.style.transition = "none";
        el.style.transform = `translateX(${Math.min(distance, 160) * 0.35}px)`;
        el.style.opacity = `${1 - progress * 0.25}`;

        indicator.style.transition = "none";
        indicator.style.opacity = `${progress}`;
        indicator.style.transform = `translate(${-56 + progress * 76}px, -50%) scale(${0.6 + progress * 0.4})`;

        if (armed !== swipeArmed) {
            swipeArmed = armed;
            indicator.classList.toggle("armed", armed);
            if (armed && navigator.vibrate) navigator.vibrate(8);
        }
    };

    const resetSwipe = (animate = true) => {
        const transition = animate ? "transform 260ms cubic-bezier(0.22, 1, 0.36, 1), opacity 260ms ease" : "none";
        el.style.transition = transition;
        el.style.transform = "";
        el.style.opacity = "";
        indicator.style.transition = transition;
        indicator.style.opacity = "0";
        indicator.style.transform = "translate(-56px, -50%) scale(0.6)";
        indicator.classList.remove("armed");
        swipeArmed = false;
    };

    const getDistance = (firstTouch, secondTouch) => Math.hypot(
        secondTouch.clientX - firstTouch.clientX,
        secondTouch.clientY - firstTouch.clientY);

    // While pinching, the size is changed directly in the page once per frame, so the
    // zoom follows the fingers smoothly. .NET is told only once, when the pinch ends.
    const reportFontSize = (fontSize, immediately = false) => {
        pendingFontSize = Math.min(maxFontSize, Math.max(minFontSize, fontSize));

        const draw = () => {
            animationFrame = 0;
            el.style.fontSize = `${pendingFontSize}rem`;
        };

        if (immediately) {
            if (animationFrame) cancelAnimationFrame(animationFrame);
            draw();
            if (Math.abs(pendingFontSize - lastReportedFontSize) >= 0.01) {
                lastReportedFontSize = pendingFontSize;
                dotNetRef.invokeMethodAsync('OnFontSizeChanged', pendingFontSize);
            }
        } else if (!animationFrame) {
            animationFrame = requestAnimationFrame(draw);
        }
    };

    const onTouchStart = (event) => {
        if (event.touches.length === 2) {
            pinchStartDistance = getDistance(event.touches[0], event.touches[1]);
            pinchStartFontSize = parseFloat(getComputedStyle(el).fontSize) / rootFontSize;
            lastReportedFontSize = pinchStartFontSize;
            pendingFontSize = pinchStartFontSize;
            if (swiping) resetSwipe();
            swiping = null;
            longPressStart = null;
            return;
        }

        if (event.touches.length === 1) {
            const touch = event.touches[0];
            longPressStart = { time: Date.now(), x: touch.clientX, y: touch.clientY, moved: false };
            swiping = null;
        }
    };

    const onTouchMove = (event) => {
        if (event.touches.length === 2 && pinchStartDistance > 0) {
            event.preventDefault();
            const distance = getDistance(event.touches[0], event.touches[1]);
            reportFontSize(pinchStartFontSize * (distance / pinchStartDistance));
            return;
        }

        if (longPressStart && event.touches.length === 1) {
            const touch = event.touches[0];
            const deltaX = touch.clientX - longPressStart.x;
            const deltaY = touch.clientY - longPressStart.y;

            if (Math.hypot(deltaX, deltaY) > 12) {
                longPressStart.moved = true;
            }

            if (swiping === null && Math.hypot(deltaX, deltaY) > swipeLockDistance) {
                swiping = deltaX > 0 && Math.abs(deltaX) > Math.abs(deltaY) * 1.3;
            }

            if (swiping) {
                event.preventDefault();
                showSwipe(deltaX);
            }
        }
    };

    const onTouchEnd = async (event) => {
        if (pinchStartDistance > 0) {
            if (event.touches.length < 2) {
                reportFontSize(pendingFontSize, true);
                pinchStartDistance = 0;
            }
            return;
        }

        if (swiping && longPressStart) {
            const armed = swipeArmed;
            swiping = null;
            longPressStart = null;

            if (armed) {
                // Slide the lyrics out to the right, then go back.
                el.style.transition = "transform 180ms ease-in, opacity 180ms ease-in";
                el.style.transform = "translateX(45%)";
                el.style.opacity = "0";
                indicator.style.transition = "opacity 180ms ease";
                indicator.style.opacity = "0";
                setTimeout(() => window.eHarfa.navigateBack('/'), 150);
                // Still here (Back only closed the full screen): the lyrics return.
                setTimeout(() => { if (el.isConnected) resetSwipe(); }, 700);
            } else {
                resetSwipe();
            }
            return;
        }

        if (longPressStart && !longPressStart.moved && Date.now() - longPressStart.time >= 550) {
            event.preventDefault();
            const copied = await window.eHarfa.copyToClipboard(textToCopy);
            if (copied && navigator.vibrate) navigator.vibrate(30);
            dotNetRef.invokeMethodAsync('OnSongCopied', copied);
        }

        longPressStart = null;
    };

    const onTouchCancel = () => {
        if (pinchStartDistance > 0) reportFontSize(pendingFontSize, true);
        if (swiping) resetSwipe();
        pinchStartDistance = 0;
        longPressStart = null;
        swiping = null;
    };

    const onContextMenu = (event) => event.preventDefault();

    // One tap on the song hides the header, the bottom bar and the action button,
    // so only the lyrics stay on screen; another tap brings them back.
    // Scrolling, pinching, swiping, a long press or a tap that only stops a
    // scroll do not count as a tap.
    const tapArea = el.closest(".mud-main-content") || el;
    const tapMaxDuration = 350;
    const tapMaxMove = 10;
    let tapStart = null;
    let lastScrollTime = 0;

    const onAreaScroll = () => { lastScrollTime = Date.now(); };

    const onAreaTouchStart = (event) => {
        const touch = event.touches[0];
        const ignored = event.touches.length !== 1
            || Date.now() - lastScrollTime < 150
            || event.target.closest?.("button, a, input, .song-actions, .song-actions-backdrop, .lists-sheet, .lists-sheet-backdrop");

        tapStart = ignored ? null : { time: Date.now(), x: touch.clientX, y: touch.clientY };
    };

    const onAreaTouchMove = (event) => {
        if (!tapStart) return;
        const touch = event.touches[0];
        if (event.touches.length !== 1
            || Math.hypot(touch.clientX - tapStart.x, touch.clientY - tapStart.y) > tapMaxMove) {
            tapStart = null;
        }
    };

    const onAreaTouchEnd = (event) => {
        if (!tapStart) return;
        const isTap = event.touches.length === 0 && Date.now() - tapStart.time <= tapMaxDuration;
        tapStart = null;
        if (isTap) document.documentElement.classList.toggle("eharfa-immersive");
    };

    const onAreaTouchCancel = () => { tapStart = null; };

    tapArea.addEventListener('scroll', onAreaScroll, { passive: true });
    tapArea.addEventListener('touchstart', onAreaTouchStart, { passive: true });
    tapArea.addEventListener('touchmove', onAreaTouchMove, { passive: true });
    tapArea.addEventListener('touchend', onAreaTouchEnd, { passive: true });
    tapArea.addEventListener('touchcancel', onAreaTouchCancel, { passive: true });

    el.addEventListener('touchstart', onTouchStart, { passive: true });
    el.addEventListener('touchmove', onTouchMove, { passive: false });
    el.addEventListener('touchend', onTouchEnd, { passive: false });
    el.addEventListener('touchcancel', onTouchCancel, { passive: true });
    el.addEventListener('contextmenu', onContextMenu);

    window.eHarfa.songGestureCleanups[className] = () => {
        if (animationFrame) cancelAnimationFrame(animationFrame);
        indicator.remove();
        tapArea.removeEventListener('scroll', onAreaScroll);
        tapArea.removeEventListener('touchstart', onAreaTouchStart);
        tapArea.removeEventListener('touchmove', onAreaTouchMove);
        tapArea.removeEventListener('touchend', onAreaTouchEnd);
        tapArea.removeEventListener('touchcancel', onAreaTouchCancel);
        // Leaving the song: the header and the bottom bar come back.
        document.documentElement.classList.remove("eharfa-immersive");
        el.removeEventListener('touchstart', onTouchStart);
        el.removeEventListener('touchmove', onTouchMove);
        el.removeEventListener('touchend', onTouchEnd);
        el.removeEventListener('touchcancel', onTouchCancel);
        el.removeEventListener('contextmenu', onContextMenu);
        delete window.eHarfa.songGestureCleanups[className];
    };
};

window.eHarfa.disposeSongGestures = (className) => {
    window.eHarfa.songGestureCleanups[className]?.();
};
