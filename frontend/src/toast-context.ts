import { createContext, useContext } from 'react'

export type ToastVariant = 'success' | 'error' | 'warn' | 'info'

export interface ToastApi {
  push: (message: string, variant?: ToastVariant) => void
}

export interface ToastItem {
  id: number
  message: string
  variant: ToastVariant
}

export const ToastCtx = createContext<ToastApi>({ push: () => {} })

export function useToast(): ToastApi {
  return useContext(ToastCtx)
}
