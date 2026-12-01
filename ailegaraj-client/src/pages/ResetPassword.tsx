import { useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ArrowLeft, Lock, CheckCircle2 } from "lucide-react";
import api from "../services/api";

export default function ResetPassword() {
    const [params] = useSearchParams();
    const [password, setPassword] = useState("");
    const [passwordAgain, setPasswordAgain] = useState("");
    const [loading, setLoading] = useState(false);
    const [error, setError] = useState("");
    const [success, setSuccess] = useState("");

    const submit = async (event: FormEvent) => {
        event.preventDefault();
        setError("");

        if (password !== passwordAgain) {
            setError("Şifreler eşleşmiyor.");
            return;
        }

        setLoading(true);
        try {
            const response = await api.post("/auth/reset-password", {
                userId: params.get("userId"),
                token: params.get("token"),
                newPassword: password,
            });
            setSuccess(response.data.message);
        } catch (caught) {
            const data = caught as {
                response?: { data?: { message?: string; errors?: string[] } };
            };
            setError(data.response?.data?.message || data.response?.data?.errors?.join(" ") || "Şifre sıfırlanamadı.");
        } finally {
            setLoading(false);
        }
    };

    return (
        <div className="min-h-screen flex items-center justify-center bg-[#F8F7FA] p-6">
            <form onSubmit={submit} className="w-full max-w-md rounded-3xl border border-slate-100 bg-white p-8 shadow-[0_20px_60px_rgba(36,0,70,0.08)]">
                <Link to="/login" className="mb-8 inline-flex items-center gap-2 text-sm font-semibold text-[#5A189A]">
                    <ArrowLeft size={17} /> Girişe dön
                </Link>
                <h1 className="text-3xl font-bold text-[#240046]">Yeni şifre</h1>
                <p className="mt-2 text-sm text-slate-500">Hesabınız için yeni ve güçlü bir şifre belirleyin.</p>

                <label className="mt-7 block text-sm font-semibold text-slate-700">Yeni şifre</label>
                <div className="mt-2 flex items-center rounded-xl border border-slate-200 px-4 focus-within:border-[#974CE0] focus-within:ring-2 focus-within:ring-[#974CE0]/10">
                    <Lock size={18} className="text-slate-400" />
                    <input type="password" required minLength={8} value={password} onChange={(event) => setPassword(event.target.value)} className="w-full bg-transparent p-3.5 outline-none" />
                </div>

                <label className="mt-4 block text-sm font-semibold text-slate-700">Yeni şifre tekrar</label>
                <div className="mt-2 flex items-center rounded-xl border border-slate-200 px-4 focus-within:border-[#974CE0] focus-within:ring-2 focus-within:ring-[#974CE0]/10">
                    <Lock size={18} className="text-slate-400" />
                    <input type="password" required minLength={8} value={passwordAgain} onChange={(event) => setPasswordAgain(event.target.value)} className="w-full bg-transparent p-3.5 outline-none" />
                </div>

                {error && <p className="mt-4 rounded-xl bg-red-50 p-3 text-sm text-red-600">{error}</p>}
                {success && (
                    <div className="mt-4 flex gap-2 rounded-xl bg-emerald-50 p-3 text-sm text-emerald-700">
                        <CheckCircle2 size={18} /> {success}
                    </div>
                )}

                <button disabled={loading || Boolean(success)} className="mt-6 w-full rounded-xl bg-[#5A189A] p-4 font-semibold text-white hover:bg-[#240046] disabled:opacity-60">
                    {loading ? "Güncelleniyor..." : "Şifreyi güncelle"}
                </button>
            </form>
        </div>
    );
}
