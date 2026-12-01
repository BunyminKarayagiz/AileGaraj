import { useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { ArrowLeft, Mail, Send } from "lucide-react";
import api from "../services/api";

export default function ForgotPassword() {
    const [email, setEmail] = useState("");
    const [loading, setLoading] = useState(false);
    const [message, setMessage] = useState("");

    const submit = async (event: FormEvent) => {
        event.preventDefault();
        setLoading(true);
        setMessage("");

        try {
            const response = await api.post("/auth/forgot-password", { email });
            setMessage(response.data.message);
        } catch {
            setMessage("İşlem gerçekleştirilemedi. Lütfen daha sonra tekrar deneyin.");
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
                <h1 className="text-3xl font-bold text-[#240046]">Şifrenizi sıfırlayın</h1>
                <p className="mt-2 text-sm leading-6 text-slate-500">
                    Hesabınıza bağlı e-posta adresini girin. Adrese şifre sıfırlama bağlantısı gönderilecek.
                </p>

                <label className="mt-7 block text-sm font-semibold text-slate-700" htmlFor="forgot-email">E-posta adresi</label>
                <div className="mt-2 flex items-center rounded-xl border border-slate-200 px-4 focus-within:border-[#974CE0] focus-within:ring-2 focus-within:ring-[#974CE0]/10">
                    <Mail size={18} className="text-slate-400" />
                    <input
                        id="forgot-email"
                        type="email"
                        required
                        value={email}
                        onChange={(event) => setEmail(event.target.value)}
                        placeholder="ornek@mail.com"
                        className="w-full bg-transparent p-3.5 outline-none"
                    />
                </div>

                {message && <p className="mt-4 rounded-xl bg-purple-50 p-3 text-sm text-[#5A189A]">{message}</p>}

                <button disabled={loading} className="mt-6 flex w-full items-center justify-center gap-2 rounded-xl bg-[#5A189A] p-4 font-semibold text-white hover:bg-[#240046] disabled:opacity-60">
                    <Send size={18} />
                    {loading ? "Gönderiliyor..." : "Sıfırlama bağlantısı gönder"}
                </button>
            </form>
        </div>
    );
}
