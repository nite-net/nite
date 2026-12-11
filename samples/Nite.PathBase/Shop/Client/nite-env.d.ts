// Types for Nite's built-in modules and for what the compiler gives client code.
declare module "nite:config" {
  /** What NiteOptions.ClientConfig returns in Program.cs, written into each page by the server. */
  export interface NiteClientConfig {
    /** The other app behind the gateway. */
    otherApp?: { name: string; url: string };
  }

  export const config: Readonly<NiteClientConfig>;
  export default config;
}

interface ImportMetaEnv {
  readonly MODE: string;
  readonly DEV: boolean;
  readonly PROD: boolean;
  /** The path base the page was served under, with a trailing slash: "/" or "/shop/". */
  readonly BASE_URL: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}

/** An image imported from code is its URL. */
declare module "*.svg" {
  const url: string;
  export default url;
}
