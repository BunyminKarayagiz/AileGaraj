
import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { CarFront, Mail, Lock, ArrowRight, ShieldCheck } from "lucide-react";
import { motion } from "framer-motion";
import axios from "axios";
import { useAuth } from "../context/AuthContext";

function Login() {
    const navigate = useNavigate();
    const { login } = useAuth();

    const [email, setEmail] = useState("");
    const [password, setPassword] = useState("");
    const [error, setError] = useState("");
    const [loading, setLoading] = useState(false);

    const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
        e.preventDefault();
        setError("");
        setLoading(true);

        try {
            await login({ email, password });
            navigate("/dashboard");
        } catch (err: unknown) {
            if (axios.isAxiosError<{ message?: string; title?: string; code?: string }>(err)) {
                if (err.response?.data?.code === "EMAIL_NOT_CONFIRMED") {
                    navigate("/check-email", { state: { email } });
                    return;
                }
                setError(
                    err.response?.data?.message ||
                    err.response?.data?.title ||
                    "Giriş başarısız. E-posta veya şifrenizi kontrol edin."
                );
            } else {
                setError("Giriş başarısız. E-posta veya şifrenizi kontrol edin.");
            }
        } finally {
            setLoading(false);
        }
    };

    return (
        <div className="min-h-screen grid lg:grid-cols-[1.05fr_0.95fr] bg-[#f8f8fc]">
            <div className="relative hidden overflow-hidden lg:flex flex-col justify-between bg-[#240046] p-12 text-white">
                <div className="absolute -right-32 -top-32 h-96 w-96 rounded-full bg-[#974CE0]/25 blur-3xl" />
                <div className="absolute bottom-20 right-20 h-64 w-64 rounded-full bg-[#E1FF00]/10 blur-3xl" />
                <div className="flex items-center gap-3">
                    <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-[#E1FF00] text-[#240046] shadow-lg">
                        <CarFront size={27} />
                    </div>
                    <span className="text-2xl font-bold">AileGaraj</span>
                </div>

                <motion.div
                    initial={{ opacity: 0, y: 20 }}
                    animate={{ opacity: 1, y: 0 }}
                    transition={{ duration: 0.6 }}
                    className="relative max-w-xl"
                >
                    <div className="mb-5 inline-flex items-center gap-2 rounded-full border border-white/10 bg-white/5 px-4 py-2 text-sm font-semibold text-[#E1FF00]">
                        <ShieldCheck size={16} />
                        Aileniz için akıllı araç yönetimi
                    </div>
                    <h1 className="text-5xl font-bold leading-[1.08] tracking-tight mb-6">
                        Ailenizin tüm yolculukları tek yerde.
                    </h1>
                    <p className="max-w-lg text-lg leading-relaxed text-purple-200">
                        Araçlarınızı yönetin, rezervasyonlarınızı planlayın
                        ve aile harcamalarınızı kolayca takip edin.
                    </p>
                </motion.div>

                <p className="text-purple-300 text-sm">
                    © 2026 AileGaraj. Tüm hakları saklıdır.
                </p>
            </div>

            <div className="flex items-center justify-center p-6 sm:p-12">
                <motion.div
                    initial={{ opacity: 0, x: 12 }}
                    animate={{ opacity: 1, x: 0 }}
                    transition={{ duration: 0.45 }}
                    className="w-full max-w-md rounded-[2rem] border border-white bg-white p-7 shadow-[0_20px_70px_rgba(36,0,70,0.08)] sm:p-10"
                >
                    <div className="lg:hidden flex items-center gap-2 mb-12">
                        <CarFront className="text-[#5A189A]" size={32} />
                        <span className="text-2xl font-bold text-[#240046]">
                            AileGaraj
                        </span>
                    </div>

                    <div className="mb-8">
                        <h2 className="text-3xl font-bold text-[#240046] mb-3">
                            Tekrar hoş geldin!
                        </h2>
                        <p className="text-gray-500">
                            Hesabına giriş yaparak devam et.
                        </p>
                    </div>

                    <form onSubmit={handleSubmit} className="space-y-5">
                        <div>
                            <label className="block text-sm font-semibold mb-2 text-gray-700">
                                E-posta adresi
                            </label>
                            <div className="flex items-center rounded-xl border border-slate-200 bg-white px-4 focus-within:border-[#974CE0] focus-within:ring-2 focus-within:ring-[#974CE0]/10 transition">
                                <Mail size={19} className="text-gray-400" />
                                <input
                                    type="email"
                                    required
                                    value={email}
                                    onChange={(e) => setEmail(e.target.value)}
                                    placeholder="ornek@mail.com"
                                    className="w-full p-4 outline-none bg-transparent"
                                />
                            </div>
                        </div>

                        <div>
                            <div className="mb-2 flex items-center justify-between">
                                <label className="block text-sm font-semibold text-gray-700">
                                    Şifre
                                </label>
                                <Link to="/forgot-password" className="text-xs font-semibold text-[#7B2CBF] hover:underline">
                                    Şifremi unuttum
                                </Link>
                            </div>
                            <div className="flex items-center rounded-xl border border-slate-200 bg-white px-4 focus-within:border-[#974CE0] focus-within:ring-2 focus-within:ring-[#974CE0]/10 transition">
                                <Lock size={19} className="text-gray-400" />
                                <input
                                    type="password"
                                    required
                                    value={password}
                                    onChange={(e) => setPassword(e.target.value)}
                                    placeholder="Şifrenizi girin"
                                    className="w-full p-4 outline-none bg-transparent"
                                />
                            </div>
                        </div>

                        {error && (
                            <div className="bg-red-50 text-red-600 text-sm p-3 rounded-xl">
                                {error}
                            </div>
                        )}

                        <button
                            type="submit"
                            disabled={loading}
                            className="w-full flex items-center justify-center gap-2 bg-[#5A189A] hover:bg-[#240046] disabled:opacity-60 text-white font-semibold p-4 rounded-xl transition"
                        >
                            {loading ? "Giriş yapılıyor..." : "Giriş Yap"}
                            {!loading && <ArrowRight size={19} />}
                        </button>
                    </form>

                    <p className="text-center text-gray-500 mt-8">
                        Henüz hesabın yok mu?{" "}
                        <Link
                            to="/register"
                            className="text-[#7B2CBF] font-semibold hover:underline"
                        >
                            Kayıt Ol
                        </Link>
                    </p>
                </motion.div>
            </div>
        </div>
    );
}

export default Login;
