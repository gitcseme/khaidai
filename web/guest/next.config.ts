import type { NextConfig } from "next";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

const config: NextConfig = {
  transpilePackages: ["@khaidai/api-client"],
  // The Guest app and the API share one origin, so the device-token cookie is first-party.
  async rewrites() {
    return [
      { source: "/api/:path*", destination: `${api}/api/:path*` },
      { source: "/hubs/:path*", destination: `${api}/hubs/:path*` },
    ];
  },
};

export default config;
