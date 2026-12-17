import { Navigate, Route, Routes, useSearchParams } from 'react-router'
import { AdminAiCallsScreen } from '../features/admin/AdminAiCallsScreen'
import { AdminApprovalsScreen } from '../features/admin/AdminApprovalsScreen'
import { AdminChildrenScreen } from '../features/admin/AdminChildrenScreen'
import { CurriculumAdminScreen } from '../features/admin/CurriculumAdminScreen'
import { CurriculumReviewScreen } from '../features/admin/CurriculumReviewScreen'
import { AdminDeliveriesScreen } from '../features/admin/AdminDeliveriesScreen'
import { AdminCalendarScreen } from '../features/admin/AdminCalendarScreen'
import { AdminJobsScreen } from '../features/admin/AdminJobsScreen'
import { AdminTeachersScreen } from '../features/admin/AdminTeachersScreen'
import { AdminClassesScreen } from '../features/admin/AdminClassesScreen'
import { AdminDemoScreen } from '../features/admin/AdminDemoScreen'
import { AdminGate } from '../features/admin/AdminGate'
import { AdminIndexScreen } from '../features/admin/AdminIndexScreen'
import { GreetingsAdminScreen } from '../features/admin/GreetingsAdminScreen'
import { LessonAudioAdminScreen } from '../features/admin/LessonAudioAdminScreen'
import { HelpfulScreen } from '../features/admin/HelpfulScreen'
import { LessonFeedbackScreen } from '../features/admin/LessonFeedbackScreen'
import { PromptsAdminScreen } from '../features/admin/PromptsAdminScreen'
import { LessonLinksAdminScreen } from '../features/admin/LessonLinksAdminScreen'
import { LoginScreen } from '../features/auth/LoginScreen'
import { TeacherGate } from '../features/auth/TeacherGate'
import { ApproveScreen } from '../features/approve/ApproveScreen'
import { BackTodayScreen } from '../features/back/BackTodayScreen'
import { PackageScreen } from '../features/approve/PackageScreen'
import { DemoAiScreen } from '../features/demo/DemoAiScreen'
import { DemoFamilyScreen } from '../features/demo/DemoFamilyScreen'
import { DemoScreen } from '../features/demo/DemoScreen'
import { ConfirmLessonScreen } from '../features/lessons/ConfirmLessonScreen'
import { ChildScreen } from '../features/missed/ChildScreen'
import { MissedScreen } from '../features/missed/MissedScreen'
import { ParentScreen } from '../features/parent/ParentScreen'
import { EveningTemplateScreen } from '../features/setup/EveningTemplateScreen'
import { GreetingScreen } from '../features/setup/GreetingScreen'
import { ProfileScreen } from '../features/profile/ProfileScreen'
import { SettingsScreen } from '../features/settings/SettingsScreen'
import { WelcomeScreen } from '../features/setup/WelcomeScreen'
import { TodayScreen } from '../features/today/TodayScreen'
import { WeeklyStarScreen } from '../features/star/WeeklyStarScreen'
import { WeekScreen } from '../features/week/WeekScreen'
import { AppShell } from './AppShell'
import { NotFound } from './NotFound'
import { TeacherLayout } from './TeacherLayout'

export function App() {
  return (
    <Routes>
      {/* The family's page: no teacher header, sign-in or language switcher (P1–P4). */}
      <Route path="p/:token" element={<ParentScreen />} />
      {/* The judges' demo shell: both phones side by side, signs in as the demo teacher itself (FR-14). */}
      <Route path="demo" element={<DemoScreen />} />
      {/* Each demo panel on its own, for a second screen or a real phone (T-126). */}
      <Route path="demo/ai" element={<DemoAiScreen />} />
      <Route path="demo/family/:childId" element={<DemoFamilyScreen />} />
      {/* Admin pages: linked from nowhere in the app, open only to a signed-in admin (D-131). */}
      <Route element={<AdminGate />}>
        <Route path="admin" element={<AdminIndexScreen />} />
        <Route path="admin/greetings" element={<GreetingsAdminScreen />} />
        <Route path="admin/lesson-audio" element={<LessonAudioAdminScreen />} />
        <Route path="admin/lesson-links" element={<LessonLinksAdminScreen />} />
        <Route path="admin/curriculum" element={<CurriculumAdminScreen />} />
        <Route path="admin/curriculum/:id" element={<CurriculumReviewScreen />} />
        <Route path="admin/classes" element={<AdminClassesScreen />} />
        <Route path="admin/children" element={<AdminChildrenScreen />} />
        <Route path="admin/teachers" element={<AdminTeachersScreen />} />
        <Route path="admin/approvals" element={<AdminApprovalsScreen />} />
        <Route path="admin/deliveries" element={<AdminDeliveriesScreen />} />
        <Route path="admin/calendar" element={<AdminCalendarScreen />} />
        <Route path="admin/jobs" element={<AdminJobsScreen />} />
        <Route path="admin/ai-calls" element={<AdminAiCallsScreen />} />
        <Route path="admin/lesson-feedback" element={<LessonFeedbackScreen />} />
        <Route path="admin/helpful" element={<HelpfulScreen />} />
        <Route path="admin/prompts" element={<PromptsAdminScreen />} />
        <Route path="admin/demo" element={<AdminDemoScreen />} />
      </Route>
      <Route element={<AppShell />}>
        <Route path="login" element={<LoginScreen />} />
        <Route element={<TeacherGate need="setup" />}>
          <Route path="welcome" element={<WelcomeScreen />} />
          <Route path="welcome/greeting" element={<GreetingScreen mode="welcome" />} />
        </Route>
        <Route element={<TeacherGate need="ready" />}>
          <Route path="setup/evening" element={<EveningTemplateScreen />} />
          <Route path="setup/greeting" element={<GreetingScreen mode="later" />} />
          <Route path="settings/greeting" element={<GreetingScreen mode="settings" />} />
          <Route path="settings/evening" element={<EveningTemplateScreen mode="settings" />} />
          <Route path="setup/star" element={<WeeklyStarScreen />} />
          <Route path="settings/star" element={<WeeklyStarScreen mode="settings" />} />
          <Route element={<TeacherLayout />}>
            <Route index element={<TodayScreen />} />
            <Route path="settings" element={<SettingsScreen />} />
            <Route path="profile" element={<ProfileScreen />} />
            <Route path="lesson" element={<ConfirmLessonScreen />} />
            <Route path="approve" element={<ApproveScreen />} />
            <Route path="approve/:id" element={<PackageScreen />} />
            <Route path="missed" element={<MissedRoute />} />
            <Route path="missed/:childId" element={<ChildScreen />} />
            <Route path="back" element={<BackTodayScreen />} />
            <Route path="week" element={<WeekScreen />} />
          </Route>
        </Route>
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  )
}

/** Back today was a filter in Missed for a day (D-96, T-95); its old link opens the Back today tab now (D-117, T-129). */
function MissedRoute() {
  const [params] = useSearchParams()
  return params.get('filter') === 'back' ? <Navigate to="/back" replace /> : <MissedScreen />
}
