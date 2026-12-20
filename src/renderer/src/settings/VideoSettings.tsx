import { useEffect, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import { Slider } from "@/components/ui/slider";
import { Switch } from "@/components/ui/switch";
import { defaultAvatarVideo, type AvatarVideo } from "../../../shared/avatarVideo";

export function VideoSettings(): React.JSX.Element {
  const [video, setVideo] = useState<AvatarVideo>();
  const [error, setError] = useState("");
  const queue = useRef(Promise.resolve());
  useEffect(() => {
    let current = true;
    void window.katarune.getAvatarVideo().then(
      value => { if (current) setVideo(value); },
      () => { if (current) setError("无法读取视频设置，请重新打开视频页。"); },
    );
    return () => { current = false; };
  }, []);

  function save(next: AvatarVideo) {
    setVideo(next);
    setError("");
    queue.current = queue.current.then(async () => {
      try {
        await window.katarune.setAvatarVideo(next);
        setError("");
      } catch {
        setError("未能应用视频设置，请重试。");
      }
    });
  }

  if (!video) return <p role="status">{error || "正在读取视频设置…"}</p>;
  const settings = video;
  function toggle(key: "hdr" | "bloom" | "compression", title: string, description: string) {
    const disabled = key !== "hdr" && !settings.hdr;
    return (
      <label className="grid min-h-16 cursor-pointer grid-cols-[1fr_auto] items-center gap-4 py-3">
        <span className="grid gap-1">
          <span id={key + "-label"} className="text-sm font-medium text-foreground-secondary">{title}</span>
          <span className="text-xs leading-5 text-muted-foreground">{description}</span>
        </span>
        <Switch data-testid={"video-" + key} aria-labelledby={key + "-label"} disabled={disabled}
          checked={settings[key]} onCheckedChange={value => save({ ...settings, [key]: value })} />
      </label>
    );
  }
  function slider(key: "threshold" | "strength" | "radius" | "knee", title: string, min: number, max: number) {
    const disabled = !settings.hdr || !(key === "knee" ? settings.compression : settings.bloom);
    return (
      <div className="grid grid-cols-[6rem_minmax(4rem,1fr)_3rem] items-center gap-3 py-1 text-sm">
        <span className="text-muted-foreground">{title}</span>
        <Slider aria-label={title} min={min} max={max} step={0.01} value={settings[key]} disabled={disabled}
          onValueChange={value => setVideo({ ...settings, [key]: value })}
          onValueCommitted={value => save({ ...settings, [key]: value })} />
        <output className="text-right tabular-nums">{settings[key].toFixed(2)}</output>
      </div>
    );
  }
  return (
    <section className="scrollbar-hidden h-full min-h-0 overflow-y-auto border bg-card p-6 md:p-8" aria-label="视频设置">
      <div className="mx-auto grid max-w-3xl gap-5">
        <header className="flex items-center justify-between gap-3">
          <h2 className="text-sm font-semibold">角色渲染</h2>
          <Button data-testid="video-reset" variant="outline" size="sm" onClick={() => save(defaultAvatarVideo)}>恢复默认</Button>
        </header>
        <p className="text-xs leading-5 text-muted-foreground">支持这些效果的角色在桌宠、沉浸场景和直播中共用此设置。</p>
        <div className="divide-y">
          {toggle("hdr", "HDR 渲染", "保留明亮区域的光照细节。关闭后暂停下方后处理，保留参数。")}
          <div className="pb-4">
            {toggle("bloom", "泛光（Bloom）", "让超过阈值的亮部向周围柔和扩散。")}
            {slider("threshold", "亮度阈值", 0, 4)}
            {slider("strength", "泛光强度", 0, 1)}
            {slider("radius", "扩散半径", 0.25, 4)}
          </div>
          <div>
            {toggle("compression", "亮部压缩", "平滑收敛高光，减少白色衣料和皮肤过曝。")}
            {slider("knee", "压缩起点", 0.25, 0.99)}
          </div>
        </div>
        {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      </div>
    </section>
  );
}
