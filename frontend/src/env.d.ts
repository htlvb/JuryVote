/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Where Keycloak lives; defaults to `<page protocol>//<page host>:8080`. */
  readonly VITE_KEYCLOAK_URL?: string
}

declare module '*.vue' {
  import type { DefineComponent } from 'vue'
  const component: DefineComponent<object, object, unknown>
  export default component
}
