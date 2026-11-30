(() => {
    const featuredProjects = document.getElementById('featured-projects');
    if (featuredProjects) window.bootstrap?.Carousel.getOrCreateInstance(featuredProjects);

    const { gsap, ScrollTrigger } = window;
    if (!gsap || !ScrollTrigger) return;

    gsap.registerPlugin(ScrollTrigger);
    const motion = gsap.matchMedia();

    motion.add('(prefers-reduced-motion: no-preference)', (context) => {
        document.querySelectorAll('[data-scroll-reveal]').forEach((section) => {
            const heading = section.querySelector('h2');
            if (!heading) return;

            ScrollTrigger.create({
                trigger: heading,
                start: 'clamp(top 92%)',
                once: true,
                onEnter: context.add(null, () => {
                    gsap.from(heading, {
                        y: 12,
                        opacity: 0.55,
                        duration: 0.45,
                        ease: 'power2.out',
                        clearProps: 'transform,opacity'
                    });
                })
            });
        });

        document.fonts?.ready.then(() => ScrollTrigger.refresh());
    });
})();
