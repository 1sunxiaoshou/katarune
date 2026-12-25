import { useEffect, useState } from "react";
import { Switch } from "@/components/ui/switch";
import type { AvatarVideo } from "../../../shared/avatarVideo";

export function VideoSettings(): React.JSX.Element {
  const [video, setVideo] = useState<AvatarVideo>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => {
    let current = true;
    void window.katarune.getAvatarVideo().then(
      value => { if (current) setVideo(value); },
      () => { if (current) setError("无法读取视频设置，请重新打开视频页。"); },
    );
    return () => { current = false; };
  }, []);

  async function save(postProcessing: boolean) {
    setSaving(true);
    setError("");
    try {
      setVideo(await window.katarune.setAvatarVideo({ postProcessing }));
    } catch {
      setError("未能应用视频设置，请重试。");
    } finally {
      setSaving(false);
    }
  }

  if (!video) return <p role="status">{error || "正在读取视频设置…"}</p>;
  return (
    <section className="scrollbar-hidden h-full min-h-0 overflow-y-auto border bg-card p-6 md:p-8" aria-label="视频设置">
      <div className="mx-auto grid max-w-3xl gap-5">
        <h2 className="text-sm font-semibold">画面效果</h2>
        <label className="grid min-h-16 cursor-pointer grid-cols-[1fr_auto] items-center gap-4 py-3">
          <span className="grid gap-1">
            <span id="post-processing-label" className="text-sm font-medium text-foreground-secondary">后处理</span>
            <span id="post-processing-description" className="text-xs leading-5 text-muted-foreground">
              为舞台和世界中的所有角色与环境启用泛光和色调映射。桌宠、沉浸和直播共用此设置。
            </span>
          </span>
          <Switch data-testid="video-post-processing" aria-labelledby="post-processing-label"
            aria-describedby="post-processing-description" checked={video.postProcessing}
            disabled={saving} onCheckedChange={value => void save(value)} />
        </label>
        {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      </div>
    </section>
  );
}
