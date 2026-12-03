import githubRelease from "../src/shared/githubRelease.json" with { type: "json" };

export default { win: { publish: { provider: "github", ...githubRelease } } };
