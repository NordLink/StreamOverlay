
export class SnowOverlay {
    constructor(container = document.body, options = {}) {
        this.container = typeof container === "string"
            ? document.getElementById(container)
            : container;

        if (!this.container) {
            throw new Error("SnowOverlay: контейнер не найден");
        }

        this.options = {
            count: 120,
            minSpeed: 12,
            maxSpeed: 35,
            minSize: 1,
            maxSize: 3,
            wind: 8,
            opacity: 0.75,
            ...options
        };

        this.canvas = document.createElement("canvas");
        this.canvas.className = "snow-overlay";

        this.ctx = this.canvas.getContext("2d");

        this.particles = [];
        this.animationId = null;
        this.lastTime = 0;
        this.width = 0;
        this.height = 0;
        this.dpr = Math.min(window.devicePixelRatio || 1, 2);

        this._animate = this._animate.bind(this);
        this._handleResize = this._handleResize.bind(this);

        this.canvas.style.cssText = `
            position: absolute;
            inset: 0;
            width: 100%;
            height: 100%;
            pointer-events: none;
            z-index: 9999;
        `;

        this.container.appendChild(this.canvas);

        this.resize();

        this.resizeObserver = new ResizeObserver(this._handleResize);
        this.resizeObserver.observe(this.container);

        window.addEventListener("resize", this._handleResize);

        this._createParticles();

        this.animationId = requestAnimationFrame(this._animate);
    }

    _createParticles() {
        this.particles = [];

        for (let i = 0; i < this.options.count; i++) {
            this.particles.push(this._createParticle(true));
        }
    }

    _createParticle(randomY = false) {
        const random = (min, max) => Math.random() * (max - min) + min;

        return {
            x: random(0, this.width),
            y: randomY ? random(0, this.height) : -10,
            size: random(this.options.minSize, this.options.maxSize),
            speed: random(this.options.minSpeed, this.options.maxSpeed),
            opacity: random(0.3, this.options.opacity),
            phase: random(0, Math.PI * 2),
            sway: random(0.3, 1.2)
        };
    }

    resize() {
        const rect = this.container.getBoundingClientRect();

        this.width = rect.width;
        this.height = rect.height;

        if (!this.width || !this.height) return;

        this.dpr = Math.min(window.devicePixelRatio || 1, 2);

        this.canvas.width = Math.round(this.width * this.dpr);
        this.canvas.height = Math.round(this.height * this.dpr);

        this.ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    }

    _handleResize() {
        this.resize();

        if (this.particles.length) {
            for (const particle of this.particles) {
                particle.x = Math.min(particle.x, this.width);
                particle.y = Math.min(particle.y, this.height);
            }
        }
    }

    _animate(timestamp) {
        if (!this.width || !this.height) {
            this.animationId = requestAnimationFrame(this._animate);
            return;
        }

        const delta = this.lastTime
            ? Math.min((timestamp - this.lastTime) / 1000, 0.1)
            : 0;

        this.lastTime = timestamp;

        const ctx = this.ctx;

        ctx.clearRect(0, 0, this.width, this.height);

        for (const particle of this.particles) {
            particle.y += particle.speed * delta;

            particle.phase += particle.sway * delta;

            particle.x += (
                Math.sin(particle.phase) * this.options.wind
            ) * delta;

            if (particle.y > this.height + 10) {
                Object.assign(particle, this._createParticle());
            }

            if (particle.x < -10) particle.x = this.width + 10;
            if (particle.x > this.width + 10) particle.x = -10;

            ctx.beginPath();
            ctx.arc(
                particle.x,
                particle.y,
                particle.size,
                0,
                Math.PI * 2
            );

            ctx.fillStyle = `rgba(255,255,255,${particle.opacity})`;
            ctx.fill();
        }

        this.animationId = requestAnimationFrame(this._animate);
    }

    destroy() {
        if (this.animationId !== null) {
            cancelAnimationFrame(this.animationId);
            this.animationId = null;
        }

        this.resizeObserver?.disconnect();

        window.removeEventListener("resize", this._handleResize);

        this.canvas.remove();
        this.particles = [];
    }
}
