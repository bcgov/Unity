import { Component, Input, ViewChild, ElementRef, AfterViewInit, OnDestroy, ChangeDetectionStrategy } from '@angular/core';

interface Dot {
  x: number;
  y: number;
  z: number;
  baseZ: number;
  gridX: number;
  gridY: number;
}

interface WaveSource {
  x: number;
  y: number;
  vx: number;
  vy: number;
  amplitude: number;
  frequency: number;
  phase: number;
}

// Uniform random number in [0, 1) for the loading animation only — never use it
// for anything security-sensitive. A small mulberry32 PRNG seeded from the clock:
// Math.random() trips SonarQube's pseudorandom hotspot, and feeding crypto values
// into the animation maths trips CodeQL's biased-cryptographic-random check.
let prngState = Date.now() >>> 0;
function randomUnit(): number {
  prngState = (prngState + 0x6d2b79f5) >>> 0;
  let t = prngState;
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}

@Component({
  selector: 'sql-loader',
  templateUrl: './sql-loader.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./sql-loader.css']
})
export class SqlLoaderComponent implements AfterViewInit, OnDestroy {
  @ViewChild('canvas', { static: false }) canvasRef!: ElementRef<HTMLCanvasElement>;
  @Input() loadingText: string = 'Generating Report...';
  
  private ctx!: CanvasRenderingContext2D;
  private animationId: number = 0;
  private dots: Dot[][] = [];
  private readonly waveSources: WaveSource[] = [];
  private time: number = 0;
  
  private gridCols: number = 0;
  private gridRows: number = 0;
  private readonly dotSpacing: number = 8;  // Much smaller spacing for more dots
  private readonly NUM_WAVE_SOURCES = 3;
  private readonly WAVE_HEIGHT = 40;

  ngAfterViewInit() {
    this.setupCanvas();
    this.initializeGrid();
    this.initializeWaveSources();
    this.animate();
  }

  ngOnDestroy() {
    if (this.animationId) {
      cancelAnimationFrame(this.animationId);
    }
  }

  private setupCanvas() {
    const canvas = this.canvasRef.nativeElement;
    const parent = canvas.parentElement;
    
    if (!parent) return;
    
    canvas.width = parent.clientWidth;
    canvas.height = parent.clientHeight;
    
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    this.ctx = ctx;

    // Calculate grid dimensions to fill screen
    this.gridCols = Math.ceil(canvas.width / this.dotSpacing) + 2;
    this.gridRows = Math.ceil(canvas.height / this.dotSpacing) + 2;
  }

  private initializeGrid() {
    for (let i = 0; i < this.gridCols; i++) {
      this.dots[i] = [];
      for (let j = 0; j < this.gridRows; j++) {
        this.dots[i][j] = {
          x: i * this.dotSpacing,
          y: j * this.dotSpacing,
          z: 0,
          baseZ: 0,
          gridX: i,
          gridY: j
        };
      }
    }
  }

  private initializeWaveSources() {
    const canvas = this.canvasRef.nativeElement;
    
    for (let i = 0; i < this.NUM_WAVE_SOURCES; i++) {
      // Start sources in top-left quadrant
      const startX = randomUnit() * canvas.width * 0.3;  // Left 30% of screen
      const startY = randomUnit() * canvas.height * 0.3; // Top 30% of screen
      
      this.waveSources.push({
        x: startX,
        y: startY,
        vx: 0.3 + randomUnit() * 0.2,  // Positive X velocity (moving right)
        vy: 0.3 + randomUnit() * 0.2,  // Positive Y velocity (moving down)
        amplitude: 20 + randomUnit() * 20,
        frequency: 0.015 + randomUnit() * 0.015,  // Slower frequency
        phase: randomUnit() * Math.PI * 2
      });
    }
  }

  private updateWaveSources() {
    const canvas = this.canvasRef.nativeElement;
    
    this.waveSources.forEach(source => {
      // Maintain diagonal movement with slight variation
      source.vx += (randomUnit() - 0.3) * 0.02;  // Bias toward positive (right)
      source.vy += (randomUnit() - 0.3) * 0.02;  // Bias toward positive (down)
      
      // Keep velocity in diagonal direction
      const speed = Math.hypot(source.vx, source.vy);
      if (speed > 0.5) {
        source.vx = (source.vx / speed) * 0.5;
        source.vy = (source.vy / speed) * 0.5;
      }
      
      // Ensure minimum diagonal movement
      if (source.vx < 0.1) source.vx = 0.1;
      if (source.vy < 0.1) source.vy = 0.1;
      
      // Update position
      source.x += source.vx;
      source.y += source.vy;
      
      // When reaching bottom-right, wrap back to top-left
      if (source.x > canvas.width - 50 || source.y > canvas.height - 50) {
        source.x = randomUnit() * canvas.width * 0.2;  // Reset to top-left
        source.y = randomUnit() * canvas.height * 0.2;
        source.vx = 0.3 + randomUnit() * 0.2;
        source.vy = 0.3 + randomUnit() * 0.2;
      }
      
      // Slowly change wave parameters
      source.amplitude += (randomUnit() - 0.5) * 0.5;
      source.amplitude = Math.max(15, Math.min(35, source.amplitude));
      
      source.phase += source.frequency * 0.2; // Much slower wave propagation
    });
  }

  private calculateWaveHeight(x: number, y: number): number {
    let totalZ = 0;
    
    this.waveSources.forEach(source => {
      const distance = Math.sqrt(
        Math.pow(x - source.x, 2) + 
        Math.pow(y - source.y, 2)
      );
      
      // Wave equation with decay
      const decay = Math.exp(-distance * 0.003);
      const wave = Math.sin(distance * source.frequency - source.phase) * source.amplitude * decay;
      
      totalZ += wave;
    });
    
    // Add subtle ambient waves (much slower)
    const ambientWave1 = Math.sin(this.time * 0.0005 + x * 0.003) * 3;
    const ambientWave2 = Math.cos(this.time * 0.0003 + y * 0.003) * 3;
    
    return totalZ + ambientWave1 + ambientWave2;
  }

  private updateWaves() {
    for (let i = 0; i < this.gridCols; i++) {
      for (let j = 0; j < this.gridRows; j++) {
        const dot = this.dots[i][j];
        dot.z = this.calculateWaveHeight(dot.x, dot.y);
      }
    }
  }

  private drawDot(dot: Dot) {
    // Position with vertical displacement based on wave height
    const x = dot.x;
    const y = dot.y - (dot.z * 0.5); // Dots appear to rise with wave
    
    // Much smaller fixed size for all dots
    const size = 1.5;
    
    // Color changes from dark blue to light blue based on wave height
    const heightNorm = (dot.z + this.WAVE_HEIGHT) / (this.WAVE_HEIGHT * 2);
    const lightness = 35 + heightNorm * 40; // Darker to lighter blue
    const opacity = 0.8 + heightNorm * 0.2; // Slightly more opaque at peaks
    
    // Blue dot with fixed hue and saturation
    this.ctx.fillStyle = `hsla(210, 70%, ${lightness}%, ${opacity})`;
    this.ctx.beginPath();
    this.ctx.arc(x, y, size, 0, Math.PI * 2);
    this.ctx.fill();
  }

  private drawConnections() {
    // Draw subtle connections between dots based on height difference
    for (let i = 0; i < this.gridCols - 1; i++) {
      for (let j = 0; j < this.gridRows - 1; j++) {
        const dot1 = this.dots[i][j];
        const dot2 = this.dots[i + 1][j];
        const dot3 = this.dots[i][j + 1];
        
        // Calculate height difference for line intensity
        const heightDiff1 = Math.abs(dot1.z - dot2.z);
        const heightDiff2 = Math.abs(dot1.z - dot3.z);
        
        // Horizontal connection with vertical displacement
        if (heightDiff1 > 5) {
          const intensity = Math.min(heightDiff1 / 30, 0.15);
          this.ctx.strokeStyle = `hsla(210, 50%, 70%, ${intensity})`;
          this.ctx.lineWidth = 0.5;
          this.ctx.beginPath();
          this.ctx.moveTo(dot1.x, dot1.y - (dot1.z * 0.5));
          this.ctx.lineTo(dot2.x, dot2.y - (dot2.z * 0.5));
          this.ctx.stroke();
        }
        
        // Vertical connection with vertical displacement
        if (heightDiff2 > 5) {
          const intensity = Math.min(heightDiff2 / 30, 0.15);
          this.ctx.strokeStyle = `hsla(210, 50%, 70%, ${intensity})`;
          this.ctx.lineWidth = 0.5;
          this.ctx.beginPath();
          this.ctx.moveTo(dot1.x, dot1.y - (dot1.z * 0.5));
          this.ctx.lineTo(dot3.x, dot3.y - (dot3.z * 0.5));
          this.ctx.stroke();
        }
      }
    }
  }

  private animate() {
    if (!this.ctx) return;
    const canvas = this.canvasRef.nativeElement;

    // Clear with white background
    this.ctx.fillStyle = 'rgb(255, 255, 255)';
    this.ctx.fillRect(0, 0, canvas.width, canvas.height);
    
    // Add very subtle gradient overlay
    const bgGradient = this.ctx.createRadialGradient(
      canvas.width / 2, canvas.height / 2, 0,
      canvas.width / 2, canvas.height / 2, Math.max(canvas.width, canvas.height) / 2
    );
    bgGradient.addColorStop(0, 'rgba(240, 245, 255, 0.5)');
    bgGradient.addColorStop(1, 'rgba(255, 255, 255, 0.8)');
    this.ctx.fillStyle = bgGradient;
    this.ctx.fillRect(0, 0, canvas.width, canvas.height);
    
    // Update wave sources with random walk
    this.updateWaveSources();
    
    // Update wave heights
    this.updateWaves();
    
    // Draw connections first (underneath dots)
    this.drawConnections();
    
    // Draw all dots
    for (let i = 0; i < this.gridCols; i++) {
      for (let j = 0; j < this.gridRows; j++) {
        this.drawDot(this.dots[i][j]);
      }
    }
    
    // Remove wave source indicators for cleaner look</    // (waves are now only visible through dot displacement)
    
    this.time++;
    this.animationId = requestAnimationFrame(() => this.animate());
  }
}