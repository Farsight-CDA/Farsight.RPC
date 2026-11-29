import {
  Router,
  Route,
  Navigate,
  useLocation,
  useParams,
  type RouteSectionProps,
} from "@solidjs/router";
import type { Component } from "solid-js";
import { AuthProvider, type AuthState } from "./lib/auth";
import RequireAuth from "./components/RequireAuth";
import LoginPage from "./pages/LoginPage";
import DashboardPage from "./pages/DashboardPage";
import ApplicationNewPage from "./pages/ApplicationNewPage";
import ApplicationLayout from "./pages/ApplicationLayout";
import ApplicationRpcsPage from "./pages/ApplicationRpcsPage";
import ApplicationApiKeysPage from "./pages/ApplicationApiKeysPage";
import ApplicationGeneralPage from "./pages/ApplicationGeneralPage";
import ApplicationEnvironmentsPage from "./pages/ApplicationEnvironmentsPage";
import ApplicationProvidersPage from "./pages/ApplicationProvidersPage";
import ApplicationPolicyPage from "./pages/ApplicationPolicyPage";
import {
  ReferenceDataProvider,
  type ReferenceDataSnapshot,
} from "./lib/reference-data";
import { ApplicationDataProvider } from "./lib/application-data";
import { WalletDataProvider } from "./lib/wallet-data";
import ErrorGroupsPage from "./pages/ErrorGroupsPage";
import ErrorGroupNewPage from "./pages/ErrorGroupNewPage";
import ErrorGroupLayout from "./pages/ErrorGroupLayout";
import ErrorGroupGeneralPage from "./pages/ErrorGroupGeneralPage";
import ErrorGroupMatchedPage from "./pages/ErrorGroupMatchedPage";
import HomePage from "./pages/HomePage";
import AccountPage from "./pages/AccountPage";
import WalletsPage from "./pages/WalletsPage";
import WalletNewPage from "./pages/WalletNewPage";
import WalletLayout from "./pages/WalletLayout";
import WalletGeneralPage from "./pages/WalletGeneralPage";
import WalletPrivateKeysPage from "./pages/WalletPrivateKeysPage";
import WalletPrivateKeyGroupsPage from "./pages/WalletPrivateKeyGroupsPage";

function requireAuth(Page: Component) {
  return () => (
    <RequireAuth>
      <Page />
    </RequireAuth>
  );
}

function ApplicationShell(props: RouteSectionProps) {
  return (
    <RequireAuth>
      <ApplicationDataProvider>
        <ApplicationLayout>{props.children}</ApplicationLayout>
      </ApplicationDataProvider>
    </RequireAuth>
  );
}

// Rules, tags and checks moved into the policy tab.
function RedirectToPolicy() {
  const params = useParams();
  const location = useLocation();
  return <Navigate href={`/applications/${params.applicationId}/policy${location.search}`} />;
}

function ErrorGroupShell(props: RouteSectionProps) {
  return (
    <RequireAuth>
      <ErrorGroupLayout>{props.children}</ErrorGroupLayout>
    </RequireAuth>
  );
}

function WalletShell(props: RouteSectionProps) {
  return (
    <RequireAuth>
      <WalletDataProvider>
        <WalletLayout>{props.children}</WalletLayout>
      </WalletDataProvider>
    </RequireAuth>
  );
}

type AppProps = {
  initialAuthState?: AuthState;
  initialReferenceData?: ReferenceDataSnapshot;
};

export default function App(props: AppProps) {
  return (
    <AuthProvider initialState={props.initialAuthState}>
      <ReferenceDataProvider
        initialData={props.initialReferenceData}
        initialToken={props.initialAuthState?.token ?? null}
      >
        <Router>
          <Route path="/login" component={LoginPage} />
          <Route path="/" component={requireAuth(HomePage)} />
          <Route path="/applications" component={requireAuth(DashboardPage)} />
          <Route path="/account" component={requireAuth(AccountPage)} />
          <Route path="/applications/new" component={requireAuth(ApplicationNewPage)} />
          <Route path="/wallets" component={requireAuth(WalletsPage)} />
          <Route path="/wallets/new" component={requireAuth(WalletNewPage)} />
          <Route path="/wallets/:walletId" component={WalletShell}>
            <Route path="/" component={WalletGeneralPage} />
            <Route path="/general" component={WalletGeneralPage} />
            <Route path="/private-keys" component={WalletPrivateKeysPage} />
            <Route
              path="/private-key-groups"
              component={WalletPrivateKeyGroupsPage}
            />
          </Route>
          <Route path="/errors" component={requireAuth(ErrorGroupsPage)} />
          <Route path="/errors/new" component={requireAuth(ErrorGroupNewPage)} />
          <Route path="/errors/:groupId" component={ErrorGroupShell}>
            <Route path="/" component={ErrorGroupGeneralPage} />
            <Route path="/general" component={ErrorGroupGeneralPage} />
            <Route path="/matched" component={ErrorGroupMatchedPage} />
          </Route>
          <Route
            path="/applications/:applicationId"
            component={ApplicationShell}
          >
            <Route path="/" component={ApplicationRpcsPage} />
            <Route path="/rpcs" component={ApplicationRpcsPage} />
            <Route path="/api-keys" component={ApplicationApiKeysPage} />
            <Route
              path="/environments"
              component={ApplicationEnvironmentsPage}
            />
            <Route path="/general" component={ApplicationGeneralPage} />
            <Route path="/providers" component={ApplicationProvidersPage} />
            <Route path="/policy" component={ApplicationPolicyPage} />
            <Route path={["/rules", "/tags", "/checks"]} component={RedirectToPolicy} />
          </Route>
          <Route path="*" component={() => <Navigate href="/" />} />
        </Router>
      </ReferenceDataProvider>
    </AuthProvider>
  );
}
