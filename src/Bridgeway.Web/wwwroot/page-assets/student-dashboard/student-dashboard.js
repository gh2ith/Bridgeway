// Explicit handlers keep HTML presentation-only and preserve native event semantics.
document.getElementById('tabBadgeProgress')?.remove();
(function () {
  document.querySelectorAll('[data-onclick="switchTab-tab-progress-1"]').forEach(element => {
    element.onclick = function(event) { window.switchTab('tab-progress'); };
  });
})();

// Public outlines only. Payment verification and lesson access are not connected.
(() => {
    'use strict';
    const catalog = [
    {
        "id": "cv",
        "category": "CV & applications",
        "title": "Build a stronger CV",
        "description": "Put your experience into words that matter. Create a clear, focused CV for your next opportunity.",
        "topics": [
            "Structure your CV",
            "Write stronger achievements",
            "Tailor it to a role"
        ],
        "modules": [
            "Choose a clear structure for your education, experience, and skills.",
            "Turn responsibilities and projects into specific, evidence-based achievements.",
            "Connect your experience to the requirements of a particular opportunity."
        ]
    },
    {
        "id": "portfolio",
        "category": "Projects & presentation",
        "title": "Create your portfolio",
        "description": "Give your projects the presentation they deserve. Show your process, decisions, and the work behind them.",
        "topics": [
            "Choose your best projects",
            "Tell the story behind your work",
            "Design your portfolio"
        ],
        "modules": [
            "Select work that demonstrates your skills and explains your contribution.",
            "Describe the problem, your process, key decisions, and what you learned.",
            "Bring your case studies together in a focused, easy-to-navigate presentation."
        ]
    },
    {
        "id": "linkedin",
        "category": "Networking & visibility",
        "title": "Grow on LinkedIn",
        "description": "Build a professional presence with purpose. Share useful ideas and start conversations that connect.",
        "topics": [
            "Strengthen your profile",
            "Create engaging posts",
            "Build meaningful connections"
        ],
        "modules": [
            "Write a clear headline and introduction that reflect your professional interests.",
            "Plan useful posts that share your learning, work, and perspective.",
            "Use thoughtful comments and conversations to build your professional network."
        ]
    }
];
    const root = document.getElementById('tab-courses');
    const dialog = document.getElementById('courseDialog');
    if (!root || !dialog) return;
    let opener = null;
    root.addEventListener('click', event => {
        const trigger = event.target.closest('button[data-course]');
        if (!trigger) return;
        const isBundle = trigger.dataset.course === 'bundle';
        const course = isBundle ? {
            category: 'The complete toolkit',
            title: 'Build all three career essentials',
            description: 'Bring your CV, portfolio, and professional presence together with all three Bridgeway courses.',
            topics: catalog.map(item => item.title),
            modules: catalog.map(item => item.description)
        } : catalog.find(item => item.id === trigger.dataset.course);
        if (!course) return;
        opener = trigger;
        document.getElementById('courseDialogCategory').textContent = course.category;
        document.getElementById('courseDialogTitle').textContent = course.title;
        document.getElementById('courseDialogDescription').textContent = course.description;
        document.getElementById('courseDialogOutlineTitle').textContent = isBundle ? 'Included courses' : 'Course outline';

        const outline = document.getElementById('courseDialogOutline');
        outline.replaceChildren();
        course.topics.forEach((topic, index) => {
            const item = document.createElement('li');
            const text = document.createElement('div');
            const title = document.createElement('strong');
            const description = document.createElement('p');
            title.textContent = topic;
            description.textContent = course.modules[index];
            text.append(title, description);
            item.append(text);
            outline.append(item);
        });
        dialog.showModal();
        dialog.scrollTop = 0;
        document.getElementById('courseDialogTitle').focus({ preventScroll: true });
    });
    dialog.querySelectorAll('[data-course-close]').forEach(button => button.addEventListener('click', () => dialog.close()));
    dialog.addEventListener('keydown', event => {
        if (event.key !== 'Tab') return;
        const controls = [...dialog.querySelectorAll('button:not(:disabled),a[href],[tabindex="0"]')].filter(element => element.getClientRects().length);
        const first = controls[0];
        const last = controls.at(-1);
        if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    });
    dialog.addEventListener('click', event => {
        if (event.target !== dialog) return;
        const rect = dialog.getBoundingClientRect();
        if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) dialog.close();
    });
    dialog.addEventListener('close', () => {
        if (opener?.getClientRects().length) opener.focus({ preventScroll: true });
    });
    window.addEventListener('hashchange', () => {
        if (location.hash !== '#tab-courses' && dialog.open) dialog.close();
    });
})();
