/** Every admin page: the nav on each page and the list on `/admin` both come from here. */
export const ADMIN_PAGES = [
  { path: '/admin/greetings', label: 'admin.nav.greetings', description: 'admin.index.greetings' },
  { path: '/admin/lesson-audio', label: 'admin.nav.lessonAudio', description: 'admin.index.lessonAudio' },
  { path: '/admin/lesson-links', label: 'admin.nav.lessonLinks', description: 'admin.index.lessonLinks' },
  { path: '/admin/curriculum', label: 'admin.nav.curriculum', description: 'admin.index.curriculum' },
  { path: '/admin/classes', label: 'admin.nav.classes', description: 'admin.index.classes' },
  { path: '/admin/children', label: 'admin.nav.children', description: 'admin.index.children' },
  { path: '/admin/teachers', label: 'admin.nav.teachers', description: 'admin.index.teachers' },
  { path: '/admin/calendar', label: 'admin.nav.calendar', description: 'admin.index.calendar' },
  { path: '/admin/approvals', label: 'admin.nav.approvals', description: 'admin.index.approvals' },
  { path: '/admin/deliveries', label: 'admin.nav.deliveries', description: 'admin.index.deliveries' },
  { path: '/admin/jobs', label: 'admin.nav.jobs', description: 'admin.index.jobs' },
  { path: '/admin/ai-calls', label: 'admin.nav.aiCalls', description: 'admin.index.aiCalls' },
  { path: '/admin/lesson-feedback', label: 'admin.nav.lessonFeedback', description: 'admin.index.lessonFeedback' },
  { path: '/admin/helpful', label: 'admin.nav.helpful', description: 'admin.index.helpful' },
  { path: '/admin/prompts', label: 'admin.nav.prompts', description: 'admin.index.prompts' },
  { path: '/admin/demo', label: 'admin.nav.demo', description: 'admin.index.demo' },
  // Not an admin page: the demo's Under the hood on its own (T-126), listed here so it is easy to find (T-142).
  { path: '/demo/ai', label: 'admin.nav.underTheHood', description: 'admin.index.underTheHood' },
] as const
