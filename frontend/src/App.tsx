import { Link, NavLink, Route, Routes, useNavigate } from 'react-router-dom';
import { useAuth } from './auth/AuthContext';
import { ProtectedRoute } from './components/ProtectedRoute';
import { AdminPage } from './pages/AdminPage';
import { LoginPage } from './pages/LoginPage';
import { NewTicketPage } from './pages/NewTicketPage';
import { RegisterPage } from './pages/RegisterPage';
import { TicketBoardPage } from './pages/TicketBoardPage';
import { UnauthorizedPage } from './pages/UnauthorizedPage';

export function App() {
  const { user, isAuthenticated, isAdmin, canManageTickets, logout } = useAuth();
  const navigate = useNavigate();

  const handleLogout = async () => {
    await logout();
    void navigate('/login');
  };

  return (
    <div className="app-shell">
      <header className="app-header">
        <div className="container header-inner">
          <div className="header-brand-group">
            <Link to="/" className="brand-link">
              <p className="eyebrow">Support Operations</p>
              <h1>Support Ticket Tracker</h1>
            </Link>

            {isAuthenticated && (
              <nav className="main-nav" aria-label="Main navigation">
                {canManageTickets && (
                  <>
                    <NavLink
                      to="/"
                      end
                      className={({ isActive }) => `nav-link ${isActive ? 'nav-link--active' : ''}`}
                    >
                      Tickets
                    </NavLink>
                    <NavLink
                      to="/tickets/new"
                      className={({ isActive }) => `nav-link ${isActive ? 'nav-link--active' : ''}`}
                    >
                      New Ticket
                    </NavLink>
                  </>
                )}

                {isAdmin && (
                  <NavLink
                    to="/admin"
                    className={({ isActive }) => `nav-link ${isActive ? 'nav-link--active' : ''}`}
                  >
                    Admin
                  </NavLink>
                )}
              </nav>
            )}
          </div>

          <div className="header-auth">
            {isAuthenticated && user ? (
              <>
                <div className="user-pill">
                  <span>{user.full_name}</span>
                  <span className={`badge ${isAdmin ? 'badge--role-admin' : 'badge--role-agent'}`}>
                    {user.roles[0] ?? 'Agent'}
                  </span>
                </div>
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  onClick={() => void handleLogout()}
                >
                  Sign Out
                </button>
              </>
            ) : (
              <Link to="/login" className="btn btn-primary btn-sm">
                Sign In
              </Link>
            )}
          </div>
        </div>
      </header>

      <main className="container main-content">
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/unauthorized" element={<UnauthorizedPage />} />
          <Route
            path="/"
            element={
              <ProtectedRoute allowedRoles={['Admin', 'Agent']}>
                <TicketBoardPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/tickets/new"
            element={
              <ProtectedRoute allowedRoles={['Admin', 'Agent']}>
                <NewTicketPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/register"
            element={
              <ProtectedRoute allowedRoles={['Admin']}>
                <RegisterPage />
              </ProtectedRoute>
            }
          />
          <Route
            path="/admin"
            element={
              <ProtectedRoute allowedRoles={['Admin']}>
                <AdminPage />
              </ProtectedRoute>
            }
          />
        </Routes>
      </main>
    </div>
  );
}

export default App;
