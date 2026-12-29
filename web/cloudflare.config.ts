import { defineConfig } from "cf/config";

export default defineConfig({
  worker: {
    name: "lub-playground",
    compatibilityDate: "2026-01-20",
    domains: ["lub.neguse.net"],
    workersDev: false,
    previewUrls: false,
  },
});
