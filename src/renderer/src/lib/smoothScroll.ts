import Lenis from "lenis";
import { useEffect, useState, type RefObject } from "react";

export type ScrollFade = "none" | "start" | "end" | "both";

export function prefersReducedMotion(): boolean {
  if (typeof window === "undefined") return true;
  return (
    document.documentElement.hasAttribute("data-reduce-motion") ||
    window.matchMedia("(prefers-reduced-motion: reduce)").matches
  );
}

export function mountSmoothScroll(): () => void {
  let lenis: Lenis | null = null;

  const sync = (): void => {
    const reduced = document.documentElement.hasAttribute("data-reduce-motion");
    if (reduced) {
      lenis?.destroy();
      lenis = null;
      return;
    }
    if (lenis) return;
    lenis = new Lenis({
      autoRaf: true,
      allowNestedScroll: "smooth",
      naiveDimensions: true,
      respectReducedMotion: true,
      lerp: 0.15,
    });
  };

  sync();
  const observer = new MutationObserver(sync);
  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["data-reduce-motion"],
  });

  return () => {
    observer.disconnect();
    lenis?.destroy();
    lenis = null;
  };
}

export function resetSmoothScroll(element: Element | null): void {
  if (element) Lenis.get(element)?.reset();
}

export function useScrollFade(
  viewportRef: RefObject<HTMLElement | null>,
  axis: "x" | "y",
  contentRef?: RefObject<HTMLElement | null>,
): ScrollFade {
  const [fade, setFade] = useState<ScrollFade>("none");

  useEffect(() => {
    const viewport = viewportRef.current;
    if (!viewport) return;
    const content = contentRef?.current ?? null;

    const update = (): void => {
      const start = axis === "x" ? viewport.scrollLeft > 1 : viewport.scrollTop > 1;
      const end = axis === "x"
        ? viewport.scrollWidth - viewport.clientWidth - viewport.scrollLeft > 1
        : viewport.scrollHeight - viewport.clientHeight - viewport.scrollTop > 1;
      setFade(start ? (end ? "both" : "start") : (end ? "end" : "none"));
    };

    const resizeObserver = new ResizeObserver(update);
    resizeObserver.observe(viewport);
    if (content) resizeObserver.observe(content);

    const mutationObserver = content ? null : new MutationObserver(update);
    mutationObserver?.observe(viewport, { childList: true });

    viewport.addEventListener("scroll", update, { passive: true });
    update();
    return () => {
      resizeObserver.disconnect();
      mutationObserver?.disconnect();
      viewport.removeEventListener("scroll", update);
    };
  }, [axis, contentRef, viewportRef]);

  return fade;
}
