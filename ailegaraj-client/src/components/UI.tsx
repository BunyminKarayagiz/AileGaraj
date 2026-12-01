import { AnimatePresence, motion } from "framer-motion";
import { AlertTriangle, CheckCircle2, Loader2, X } from "lucide-react";
import type { ReactNode } from "react";

export function PageHeader({
    eyebrow,
    title,
    description,
    action,
}: {
    eyebrow?: string;
    title: string;
    description?: string;
    action?: ReactNode;
}) {
    return (
        <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-end">
            <motion.div
                initial={{ opacity: 0, y: 8 }}
                animate={{ opacity: 1, y: 0 }}
            >
                {eyebrow && (
                    <p className="mb-2 text-[11px] font-bold uppercase tracking-[0.18em] text-[#974CE0]">
                        {eyebrow}
                    </p>
                )}
                <h1 className="text-2xl font-bold tracking-tight text-[#240046] sm:text-3xl">
                    {title}
                </h1>
                {description && (
                    <p className="mt-2 max-w-2xl text-sm leading-6 text-slate-500">
                        {description}
                    </p>
                )}
            </motion.div>
            {action}
        </div>
    );
}

export function Surface({
    children,
    className = "",
}: {
    children: ReactNode;
    className?: string;
}) {
    return (
        <motion.div
            initial={{ opacity: 0, y: 8 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.25 }}
            className={`rounded-2xl border border-slate-200/80 bg-white shadow-[0_8px_30px_rgba(36,0,70,0.04)] ${className}`}
        >
            {children}
        </motion.div>
    );
}

export function ConfirmDialog({
    open,
    title,
    description,
    confirmLabel = "Onayla",
    danger = false,
    loading = false,
    onConfirm,
    onCancel,
}: {
    open: boolean;
    title: string;
    description: string;
    confirmLabel?: string;
    danger?: boolean;
    loading?: boolean;
    onConfirm: () => void;
    onCancel: () => void;
}) {
    return (
        <AnimatePresence>
            {open && (
                <motion.div
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1 }}
                    exit={{ opacity: 0 }}
                    className="fixed inset-0 z-[100] flex items-center justify-center bg-[#16002a]/45 p-4 backdrop-blur-sm"
                    role="dialog"
                    aria-modal="true"
                >
                    <motion.div
                        initial={{ opacity: 0, scale: 0.96, y: 12 }}
                        animate={{ opacity: 1, scale: 1, y: 0 }}
                        exit={{ opacity: 0, scale: 0.96, y: 12 }}
                        className="w-full max-w-md rounded-3xl border border-white/60 bg-white p-6 shadow-2xl"
                    >
                        <div className="flex items-start gap-4">
                            <div className={`rounded-xl p-3 ${danger ? "bg-red-50 text-red-600" : "bg-purple-50 text-[#5A189A]"}`}>
                                <AlertTriangle size={22} />
                            </div>
                            <div className="flex-1">
                                <h2 className="text-lg font-bold text-[#240046]">{title}</h2>
                                <p className="mt-2 text-sm leading-6 text-slate-500">{description}</p>
                            </div>
                            <button onClick={onCancel} className="rounded-lg p-1 text-slate-400 hover:bg-slate-100" aria-label="Kapat">
                                <X size={18} />
                            </button>
                        </div>
                        <div className="mt-6 flex justify-end gap-3">
                            <button onClick={onCancel} className="rounded-xl border border-slate-200 px-4 py-2.5 text-sm font-semibold text-slate-600 hover:bg-slate-50">
                                Vazgeç
                            </button>
                            <button
                                onClick={onConfirm}
                                disabled={loading}
                                className={`flex items-center gap-2 rounded-xl px-4 py-2.5 text-sm font-semibold text-white disabled:opacity-60 ${danger ? "bg-red-600 hover:bg-red-700" : "bg-[#5A189A] hover:bg-[#240046]"}`}
                            >
                                {loading && <Loader2 size={16} className="animate-spin" />}
                                {confirmLabel}
                            </button>
                        </div>
                    </motion.div>
                </motion.div>
            )}
        </AnimatePresence>
    );
}

export function Toast({
    message,
    visible,
}: {
    message: string;
    visible: boolean;
}) {
    return (
        <AnimatePresence>
            {visible && (
                <motion.div
                    initial={{ opacity: 0, y: 20, x: "-50%" }}
                    animate={{ opacity: 1, y: 0, x: "-50%" }}
                    exit={{ opacity: 0, y: 10, x: "-50%" }}
                    className="fixed bottom-6 left-1/2 z-[110] flex items-center gap-2 rounded-full bg-[#240046] px-5 py-3 text-sm font-semibold text-white shadow-2xl"
                >
                    <CheckCircle2 size={17} className="text-[#E1FF00]" />
                    {message}
                </motion.div>
            )}
        </AnimatePresence>
    );
}
