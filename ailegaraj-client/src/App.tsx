
import {
    BrowserRouter,
    Navigate,
    Route,
    Routes,
} from "react-router-dom";
import { lazy, Suspense } from "react";

import { useAuth } from "./context/AuthContext";
import AppLayout from "./components/AppLayout";

const Login = lazy(() => import("./pages/Login"));
const Register = lazy(() => import("./pages/Register"));
const Dashboard = lazy(() => import("./pages/Dashboard"));
const Family = lazy(() => import("./pages/Family"));
const Vehicles = lazy(() => import("./pages/Vehicles"));
const VehicleCreate = lazy(() => import("./pages/VehicleCreate"));
const Reservations = lazy(() => import("./pages/Reservations"));
const Expenses = lazy(() => import("./pages/Expenses"));
const Reports = lazy(() => import("./pages/Reports"));
const VerifyEmail = lazy(() => import("./pages/VerifyEmail"));
const CheckEmail = lazy(() => import("./pages/CheckEmail"));
const ForgotPassword = lazy(() => import("./pages/ForgotPassword"));
const ResetPassword = lazy(() => import("./pages/ResetPassword"));
const Admin = lazy(() => import("./pages/Admin"));
const AdminFamilies = lazy(() => import("./pages/AdminFamilies"));
const AdminFamilyDetail = lazy(() => import("./pages/AdminFamilyDetail"));
const AdminUsers = lazy(() => import("./pages/AdminUsers"));
const AdminVehicles = lazy(() => import("./pages/AdminVehicles"));
const AdminReservations = lazy(() => import("./pages/AdminReservations"));
const AdminExpenses = lazy(() => import("./pages/AdminExpenses"));
const AdminLogs = lazy(() => import("./pages/AdminLogs"));

function AppRoutes() {
    const { user, isAuthenticated } = useAuth();

    const isSuperAdmin =
        user?.roles?.includes("SuperAdmin") ?? false;

    const defaultRoute = isSuperAdmin
        ? "/admin"
        : "/dashboard";

    return (
        <Suspense fallback={
            <div className="flex min-h-screen items-center justify-center bg-[#f8f8fc]">
                <div className="h-9 w-9 animate-spin rounded-full border-4 border-purple-100 border-t-[#5A189A]" />
            </div>
        }>
        <Routes>
            <Route
                path="/login"
                element={
                    isAuthenticated
                        ? <Navigate to={defaultRoute} replace />
                        : <Login />
                }
            />

            <Route
                path="/register"
                element={
                    isAuthenticated
                        ? <Navigate to={defaultRoute} replace />
                        : <Register />
                }
            />

            <Route path="/verify-email" element={<VerifyEmail />} />
            <Route path="/check-email" element={<CheckEmail />} />
            <Route path="/forgot-password" element={<ForgotPassword />} />
            <Route path="/reset-password" element={<ResetPassword />} />

            <Route
                element={
                    isAuthenticated
                        ? <AppLayout />
                        : <Navigate to="/login" replace />
                }
            >
                <Route
                    path="/admin"
                    element={
                        isSuperAdmin
                            ? <Admin />
                            : <Navigate to="/dashboard" replace />
                    }
                />

                <Route
                    path="/admin/families"
                    element={
                        isSuperAdmin
                            ? <AdminFamilies />
                            : <Navigate to="/dashboard" replace />
                    }
                />

                <Route
                    path="/admin/families/:id"
                    element={
                        isSuperAdmin
                            ? <AdminFamilyDetail />
                            : <Navigate to="/dashboard" replace />
                    }
                />

                <Route
                    path="/admin/users"
                    element={isSuperAdmin ? <AdminUsers /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/users/:id"
                    element={isSuperAdmin ? <AdminUsers /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/vehicles"
                    element={isSuperAdmin ? <AdminVehicles /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/vehicles/:id"
                    element={isSuperAdmin ? <AdminVehicles /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/reservations"
                    element={isSuperAdmin ? <AdminReservations /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/reservations/:id"
                    element={isSuperAdmin ? <AdminReservations /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/expenses"
                    element={isSuperAdmin ? <AdminExpenses /> : <Navigate to="/dashboard" replace />}
                />
                <Route
                    path="/admin/logs"
                    element={isSuperAdmin ? <AdminLogs /> : <Navigate to="/dashboard" replace />}
                />

                <Route path="/dashboard" element={<Dashboard />} />
                <Route path="/family" element={<Family />} />
                <Route path="/vehicles" element={<Vehicles />} />
                <Route path="/vehicles/create" element={<VehicleCreate />} />
                <Route path="/reservations" element={<Reservations />} />
                <Route path="/expenses" element={<Expenses />} />
                <Route path="/reports" element={<Reports />} />
            </Route>

            <Route
                path="/"
                element={<Navigate to={defaultRoute} replace />}
            />

            <Route
                path="*"
                element={
                    <Navigate
                        to={isAuthenticated ? defaultRoute : "/login"}
                        replace
                    />
                }
            />
        </Routes>
        </Suspense>
    );
}

export default function App() {
    return (
        <BrowserRouter>
            <AppRoutes />
        </BrowserRouter>
    );
}
