(() => {
  'use strict';

  const hasWebViewBridge = !!(window.chrome && window.chrome.webview);
  const reducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  // UI refs
  const el = {
    deviceName: document.getElementById('deviceName'),
    statusDot: document.getElementById('statusDot'),
    statusText: document.getElementById('statusText'),
    btnDiagnostics: document.getElementById('btnDiagnostics'),
    autoToggle: document.getElementById('autoToggle'),
    modeLabel: document.getElementById('modeLabel'),
    alertStrip: document.getElementById('alertStrip'),
    alertMessage: document.getElementById('alertMessage'),
    alertAction: document.getElementById('alertAction'),

    fan1Rpm: document.getElementById('fan1Rpm'),
    fan2Rpm: document.getElementById('fan2Rpm'),
    fan1Duty: document.getElementById('fan1Duty'),
    fan2Duty: document.getElementById('fan2Duty'),

    speedSlider: document.getElementById('speedSlider'),
    sliderFill: document.getElementById('sliderFill'),
    speedValue: document.getElementById('speedValue'),
    throttleHint: document.getElementById('throttleHint'),
    btnBiosAuto: document.getElementById('btnBiosAuto'),

    cpuModel: document.getElementById('cpuModel'),
    cpuTemp: document.getElementById('cpuTemp'),
    cpuTempBar: document.getElementById('cpuTempBar'),
    cpuLoad: document.getElementById('cpuLoad'),
    gpuModel: document.getElementById('gpuModel'),
    gpuTemp: document.getElementById('gpuTemp'),
    gpuTempBar: document.getElementById('gpuTempBar'),
    gpuLoad: document.getElementById('gpuLoad'),
    gpuPower: document.getElementById('gpuPower'),
    gpuVram: document.getElementById('gpuVram'),
    ramPct: document.getElementById('ramPct'),
    ramBar: document.getElementById('ramBar'),
    ramUsed: document.getElementById('ramUsed'),
    ramTotal: document.getElementById('ramTotal'),

    curveMeta: document.getElementById('curveMeta'),
    curveLine: document.getElementById('curveLine'),
    curveArea: document.getElementById('curveArea'),
    curveCrossX: document.getElementById('curveCrossX'),
    curveDot: document.getElementById('curveDot'),
    curveDotOuter: document.getElementById('curveDotOuter'),
    th1: document.getElementById('th1'),
    th2: document.getElementById('th2'),
    th3: document.getElementById('th3'),

    drawerBackdrop: document.getElementById('drawerBackdrop'),
    diagDrawer: document.getElementById('diagDrawer'),
    btnCloseDrawer: document.getElementById('btnCloseDrawer'),
    dElevated: document.getElementById('dElevated'),
    dWmiStatus: document.getElementById('dWmiStatus'),
    dRawCpuDuty: document.getElementById('dRawCpuDuty'),
    dRawGpuDuty: document.getElementById('dRawGpuDuty'),
    dAutoFixed: document.getElementById('dAutoFixed'),
    dFixedSpeed: document.getElementById('dFixedSpeed'),
    dRpm12: document.getElementById('dRpm12'),
    dRpm34: document.getElementById('dRpm34'),
    dAppliedRaw: document.getElementById('dAppliedRaw'),
    dGpuWmi: document.getElementById('dGpuWmi'),
    dErrorBox: document.getElementById('dErrorBox'),
    chkRestoreAuto: document.getElementById('chkRestoreAuto'),
    btnReconnect: document.getElementById('btnReconnect'),
    btnResetBios: document.getElementById('btnResetBios'),
  };

  // App state
  const state = {
    autoMode: true,
    autoStrategy: 'curve',
    autoProfile: 'balanced',
    targetSpeed: 45,
    isDragging: false,
    lastDragTs: 0,
    effectiveTemp: 48,
    cpuTemp: 48,
    gpuTemp: 46,
    cpuTargetSpeed: 45,
    gpuTargetSpeed: 45,
    dutyScale: '229',
    controlMethod: 'fixed',
    curvePoints: [
      { temp: 38, speed: 22 },
      { temp: 50, speed: 36 },
      { temp: 62, speed: 54 },
      { temp: 73, speed: 72 },
      { temp: 82, speed: 90 },
      { temp: 90, speed: 100 },
    ],
  };

  function sendCommand(payload) {
    if (hasWebViewBridge) {
      window.chrome.webview.postMessage(JSON.stringify(payload));
    }
  }

  function lerpColor(t) {
    // 0 -> cryo cyan (#5CE1E6), 0.55 -> thermal amber (#F5A623), 1 -> coral (#FF5C4D)
    const c = Math.max(0, Math.min(1, t));
    if (c < 0.55) {
      const k = c / 0.55;
      return [
        Math.round(92 + (245 - 92) * k),
        Math.round(225 + (166 - 225) * k),
        Math.round(230 + (35 - 230) * k),
      ];
    }
    const k = (c - 0.55) / 0.45;
    return [
      Math.round(245 + (255 - 245) * k),
      Math.round(166 + (92 - 166) * k),
      Math.round(35 + (77 - 35) * k),
    ];
  }

  function tempToNorm(temp) {
    return Math.max(0, Math.min(1, (temp - 48) / 40));
  }

  function setThermalTheme(temp) {
    const rgb = lerpColor(tempToNorm(temp));
    document.documentElement.style.setProperty('--thermal-rgb', `${rgb[0]}, ${rgb[1]}, ${rgb[2]}`);
    document.documentElement.style.setProperty('--thermal', `rgb(${rgb[0]}, ${rgb[1]}, ${rgb[2]})`);
  }

  function tempClass(temp) {
    if (temp == null) return '';
    if (temp >= 82) return 'is-hot';
    if (temp >= 68) return 'is-warm';
    return '';
  }

  function updateSliderVisual(val) {
    const v = Math.max(0, Math.min(100, Math.round(val)));
    el.speedSlider.value = String(v);
    el.sliderFill.style.width = `${v}%`;
    el.speedValue.textContent = String(v);
  }

  // ---- Photorealistic Dual-Turbine Canvas Engine ----
  const impellerImg = new Image();
  let impellerReady = false;
  impellerImg.onload = () => { impellerReady = true; };
  impellerImg.src = 'assets/impeller.png';

  function createTurbine(canvas, phaseOffset) {
    return {
      canvas,
      ctx: canvas.getContext('2d'),
      angle: phaseOffset,
      velocity: 1.8,     // current rad/s
      targetSpeed: 45,   // 0..100
      temp: 48,
      flowPhase: phaseOffset,
      width: 0,
      height: 0,
      dpr: 1,
    };
  }

  const cpuTurbine = createTurbine(document.getElementById('fanCanvasCpu'), 0.2);
  const gpuTurbine = createTurbine(document.getElementById('fanCanvasGpu'), 1.1);
  const turbines = [cpuTurbine, gpuTurbine];

  function resizeTurbine(t) {
    const rect = t.canvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = Math.max(120, Math.round(rect.width * dpr));
    const h = Math.max(120, Math.round(rect.height * dpr));
    if (t.canvas.width !== w || t.canvas.height !== h) {
      t.canvas.width = w;
      t.canvas.height = h;
      t.width = w;
      t.height = h;
      t.dpr = dpr;
    }
  }

  function resizeAllTurbines() {
    turbines.forEach(resizeTurbine);
  }

  window.addEventListener('resize', resizeAllTurbines);
  resizeAllTurbines();

  function drawTurbine(t, dt) {
    const { ctx, width, height } = t;
    if (!width || !height) return;

    const cx = width / 2;
    const cy = height / 2;
    const R = Math.min(width, height) * 0.46;

    // Physics: map 0..100% slider speed to dramatic, smooth angular velocity (0..38 rad/s)
    const speedFrac = Math.max(0, Math.min(1, t.targetSpeed / 100));
    const targetVel = speedFrac <= 0.01 ? 0 : (1.6 + Math.pow(speedFrac, 1.38) * 34.0);
    // Spool up faster than coast down
    const response = targetVel > t.velocity ? 4.2 : 2.1;
    t.velocity += (targetVel - t.velocity) * Math.min(1, dt * response);

    if (!reducedMotion) {
      t.angle += t.velocity * dt;
      t.flowPhase += (0.4 + speedFrac * 3.8) * dt;
    }

    const rgb = lerpColor(tempToNorm(t.temp));
    const accentRgba = (a) => `rgba(${rgb[0]}, ${rgb[1]}, ${rgb[2]}, ${a})`;

    ctx.clearRect(0, 0, width, height);

    // 1. Subtle outer anodized chassis bezel matching the AEROFLOW app icon
    const outerBg = ctx.createRadialGradient(cx, cy - R * 0.35, R * 0.1, cx, cy, R * 1.08);
    outerBg.addColorStop(0, '#222731');
    outerBg.addColorStop(0.68, '#141820');
    outerBg.addColorStop(1, '#0C0E13');
    ctx.beginPath();
    ctx.arc(cx, cy, R * 1.02, 0, Math.PI * 2);
    ctx.fillStyle = outerBg;
    ctx.fill();

    // Chamfered top metallic lip
    const lipGrad = ctx.createLinearGradient(cx - R, cy - R, cx + R, cy + R);
    lipGrad.addColorStop(0, 'rgba(255, 255, 255, 0.24)');
    lipGrad.addColorStop(0.45, 'rgba(255, 255, 255, 0.05)');
    lipGrad.addColorStop(1, 'rgba(0, 0, 0, 0.6)');
    ctx.beginPath();
    ctx.arc(cx, cy, R * 1.01, 0, Math.PI * 2);
    ctx.lineWidth = Math.max(1.2, R * 0.012);
    ctx.strokeStyle = lipGrad;
    ctx.stroke();

    // 2. Machined concentric groove texture
    ctx.beginPath();
    ctx.arc(cx, cy, R * 0.945, 0, Math.PI * 2);
    ctx.lineWidth = R * 0.075;
    ctx.strokeStyle = '#0D1016';
    ctx.stroke();

    // Subtle brushed groove lines
    for (let i = 0; i < 3; i++) {
      ctx.beginPath();
      ctx.arc(cx, cy, R * (0.915 + i * 0.025), 0, Math.PI * 2);
      ctx.lineWidth = Math.max(0.7, R * 0.004);
      ctx.strokeStyle = 'rgba(255, 255, 255, 0.045)';
      ctx.stroke();
    }

    // 3. Recessed dark bore behind the spinning impeller
    const impR = R * 0.78;
    ctx.beginPath();
    ctx.arc(cx, cy, impR + R * 0.03, 0, Math.PI * 2);
    ctx.fillStyle = '#07080B';
    ctx.fill();

    // 4. Spinning photorealistic brushed-titanium 9-blade impeller (with motion blur ghosts!)
    ctx.save();
    ctx.beginPath();
    ctx.arc(cx, cy, impR, 0, Math.PI * 2);
    ctx.clip();

    if (impellerReady) {
      const blurFactor = Math.max(0, (t.velocity - 6) / 28);
      const samples = blurFactor > 0.06 ? Math.min(5, 2 + Math.floor(blurFactor * 3.5)) : 1;
      const spread = blurFactor * 0.28;

      for (let s = samples - 1; s >= 0; s--) {
        const frac = samples === 1 ? 0 : s / (samples - 1);
        const drawAngle = t.angle - frac * spread;
        const alpha = samples === 1 ? 1 : (s === 0 ? 0.56 : 0.34 / (samples - 1));
        ctx.save();
        ctx.globalAlpha = alpha;
        ctx.translate(cx, cy);
        ctx.rotate(drawAngle);
        ctx.drawImage(impellerImg, -impR * 1.03, -impR * 1.03, impR * 2.06, impR * 2.06);
        ctx.restore();
      }
    } else {
      // Crisp procedural fallback while image decodes
      ctx.save();
      ctx.translate(cx, cy);
      ctx.rotate(t.angle);
      const blades = 9;
      for (let i = 0; i < blades; i++) {
        ctx.rotate((Math.PI * 2) / blades);
        ctx.beginPath();
        ctx.moveTo(0, -impR * 0.24);
        ctx.quadraticCurveTo(impR * 0.35, -impR * 0.5, impR * 0.24, -impR * 0.96);
        ctx.lineTo(-impR * 0.14, -impR * 0.96);
        ctx.quadraticCurveTo(impR * 0.05, -impR * 0.55, 0, -impR * 0.24);
        ctx.fillStyle = '#4A525F';
        ctx.fill();
      }
      ctx.restore();
    }

    // 5. Fixed studio specular light & deep shroud vignette (keeps lighting anchored while blades rush under!)
    const cavityShadow = ctx.createRadialGradient(cx, cy, impR * 0.55, cx, cy, impR * 1.01);
    cavityShadow.addColorStop(0, 'rgba(0, 0, 0, 0)');
    cavityShadow.addColorStop(0.76, 'rgba(0, 0, 0, 0.18)');
    cavityShadow.addColorStop(1, 'rgba(4, 6, 9, 0.84)');
    ctx.fillStyle = cavityShadow;
    ctx.fillRect(cx - impR, cy - impR, impR * 2, impR * 2);

    const spec = ctx.createLinearGradient(cx - impR, cy - impR, cx + impR * 0.8, cy + impR);
    spec.addColorStop(0, 'rgba(255, 255, 255, 0.12)');
    spec.addColorStop(0.32, 'rgba(255, 255, 255, 0)');
    spec.addColorStop(0.72, 'rgba(0, 0, 0, 0.12)');
    spec.addColorStop(1, accentRgba(0.14 * (0.35 + speedFrac * 0.65)));
    ctx.fillStyle = spec;
    ctx.fillRect(cx - impR, cy - impR, impR * 2, impR * 2);

    ctx.restore();

    // 6. Signature cryo-cyan / thermal groove ring (matches icon!)
    const ringR = R * 0.865;
    // Recessed groove track
    ctx.beginPath();
    ctx.arc(cx, cy, ringR, 0, Math.PI * 2);
    ctx.lineWidth = Math.max(2.2, R * 0.022);
    ctx.strokeStyle = accentRgba(0.18);
    ctx.stroke();

    // Active speed progress arc on the groove ring
    const startAng = -Math.PI * 0.5;
    const sweep = Math.PI * 2 * Math.max(0.02, speedFrac);
    ctx.save();
    ctx.beginPath();
    ctx.arc(cx, cy, ringR, startAng, startAng + sweep);
    ctx.lineCap = 'round';
    ctx.lineWidth = Math.max(2.6, R * 0.026);
    ctx.strokeStyle = accentRgba(0.55 + speedFrac * 0.45);
    ctx.shadowColor = accentRgba(0.8);
    ctx.shadowBlur = Math.max(6, R * 0.09);
    ctx.stroke();
    ctx.restore();

    // Crisp bright filament core line
    ctx.beginPath();
    ctx.arc(cx, cy, ringR, 0, Math.PI * 2);
    ctx.lineWidth = Math.max(0.8, R * 0.007);
    ctx.strokeStyle = accentRgba(0.36 + speedFrac * 0.35);
    ctx.stroke();

    // 7. Subtle airflow velocity arcs around outer bezel when spinning
    if (speedFrac > 0.06 && !reducedMotion) {
      const arcCount = 3;
      const arcLen = 0.25 + speedFrac * 0.48;
      for (let i = 0; i < arcCount; i++) {
        const a0 = t.flowPhase + (i * Math.PI * 2) / arcCount;
        ctx.beginPath();
        ctx.arc(cx, cy, R * 1.058, a0, a0 + arcLen);
        ctx.lineCap = 'round';
        ctx.lineWidth = Math.max(1, R * 0.011);
        ctx.strokeStyle = accentRgba(0.14 + speedFrac * 0.34);
        ctx.stroke();
      }
    }
  }

  let lastFrameTs = performance.now();
  function animate(now) {
    const dt = Math.min(0.05, Math.max(0.001, (now - lastFrameTs) / 1000));
    lastFrameTs = now;
    drawTurbine(cpuTurbine, dt);
    drawTurbine(gpuTurbine, dt);
    requestAnimationFrame(animate);
  }
  requestAnimationFrame(animate);

  // ---- Auto-curve SVG renderer ----
  function renderCurve(points, currentTemp, currentSpeed) {
    if (!points || !points.length) return;
    const xMin = 28, xMax = 310, yTop = 16, yBot = 88;
    const mapX = (temp) => xMin + ((Math.max(30, Math.min(100, temp)) - 30) / 70) * (xMax - xMin);
    const mapY = (spd) => yBot - (Math.max(0, Math.min(100, spd)) / 100) * (yBot - yTop);

    const pts = [{ temp: 30, speed: points[0].speed }, ...points, { temp: 100, speed: points[points.length - 1].speed }];
    const lineD = pts.map((p, i) => `${i === 0 ? 'M' : 'L'} ${mapX(p.temp).toFixed(1)} ${mapY(p.speed).toFixed(1)}`).join(' ');
    const areaD = `${lineD} L ${xMax} ${yBot} L ${xMin} ${yBot} Z`;

    el.curveLine.setAttribute('d', lineD);
    el.curveArea.setAttribute('d', areaD);

    const cx = mapX(currentTemp);
    const cy = mapY(currentSpeed);
    el.curveCrossX.setAttribute('x1', cx.toFixed(1));
    el.curveCrossX.setAttribute('x2', cx.toFixed(1));
    el.curveDot.setAttribute('cx', cx.toFixed(1));
    el.curveDot.setAttribute('cy', cy.toFixed(1));
    el.curveDotOuter.setAttribute('cx', cx.toFixed(1));
    el.curveDotOuter.setAttribute('cy', cy.toFixed(1));
  }

  // ---- Telemetry update handler ----
  function applySnapshot(s) {
    state.autoMode = !!s.autoMode;
    state.autoStrategy = s.autoStrategy || 'curve';
    state.autoProfile = s.autoProfile || 'balanced';
    state.dutyScale = s.dutyScale || '229';
    state.controlMethod = s.controlMethod || 'fixed';
    state.effectiveTemp = s.effectiveTemp || 48;
    state.cpuTemp = s.cpuTemp ?? state.effectiveTemp;
    state.gpuTemp = s.gpuTemp ?? state.effectiveTemp;
    if (s.curvePoints && s.curvePoints.length) {
      state.curvePoints = s.curvePoints;
    }

    // Header status
    el.deviceName.textContent = (s.deviceName || 'AORUS 17 XE4').replace('GIGABYTE ', '');
    el.statusDot.classList.toggle('is-ok', !!s.wmiAvailable);
    el.statusDot.classList.toggle('is-err', !s.wmiAvailable);
    el.statusText.textContent = s.wmiAvailable ? 'EC подключён' : (s.isElevated ? 'WMI недоступен' : 'Нужен Админ');

    // Auto toggle
    el.autoToggle.classList.toggle('is-on', state.autoMode);
    el.autoToggle.setAttribute('aria-checked', String(state.autoMode));
    el.modeLabel.textContent = state.autoMode ? 'АВТО' : 'РУЧНОЙ';
    el.modeLabel.classList.toggle('is-manual', !state.autoMode);

    if (state.autoMode) {
      el.throttleHint.textContent = state.autoStrategy === 'bios'
        ? 'BIOS управляет вентиляторами автоматически'
        : `Авто-кривая «${profileLabel(state.autoProfile)}» активна`;
    } else {
      el.throttleHint.textContent = 'Ручной режим — ползунок задаёт реальные обороты';
    }

    // Alert strip
    if (s.thermalWarning) {
      el.alertStrip.hidden = false;
      el.alertStrip.classList.add('is-warn');
      el.alertMessage.textContent = `Высокая температура (${Math.round(state.effectiveTemp)} °C). Рекомендуется включить АВТО или поднять обороты.`;
      el.alertAction.hidden = state.autoMode;
    } else if (!s.wmiAvailable && s.lastError) {
      el.alertStrip.hidden = false;
      el.alertStrip.classList.remove('is-warn');
      el.alertMessage.textContent = s.lastError;
      el.alertAction.hidden = true;
    } else {
      el.alertStrip.hidden = true;
    }

    // Fan RPMs & Duties
    el.fan1Rpm.textContent = s.wmiAvailable ? String(s.fan1Rpm ?? 0) : '—';
    el.fan2Rpm.textContent = s.wmiAvailable ? String(s.fan2Rpm ?? 0) : '—';

    const visualSpeed = (state.isDragging || Date.now() - state.lastDragTs < 1200)
      ? state.targetSpeed
      : s.targetSpeed;

    const fan1Pct = s.cpuDutyPct > 0 ? s.cpuDutyPct : visualSpeed;
    const fan2Pct = s.gpuDutyPct > 0 ? s.gpuDutyPct : visualSpeed;
    el.fan1Duty.textContent = `${fan1Pct}%`;
    el.fan2Duty.textContent = `${fan2Pct}%`;

    // Drive turbines smoothly with real target / duty speed (instant response while dragging slider!)
    const dragActive = state.isDragging || Date.now() - state.lastDragTs < 1400;
    cpuTurbine.targetSpeed = dragActive ? state.targetSpeed : Math.max(visualSpeed, s.fan1Rpm > 0 ? Math.min(100, s.fan1Rpm / 52) : visualSpeed);
    gpuTurbine.targetSpeed = dragActive ? state.targetSpeed : Math.max(visualSpeed, s.fan2Rpm > 0 ? Math.min(100, s.fan2Rpm / 52) : visualSpeed);
    cpuTurbine.temp = state.cpuTemp;
    gpuTurbine.temp = state.gpuTemp;

    if (!dragActive) {
      state.targetSpeed = s.targetSpeed;
      updateSliderVisual(s.targetSpeed);
    }

    setThermalTheme(state.effectiveTemp);

    // Preset highlights
    document.querySelectorAll('[data-profile]').forEach((btn) => {
      const active = state.autoMode && state.autoStrategy === 'curve' && btn.dataset.profile === state.autoProfile;
      btn.classList.toggle('is-active', active);
    });
    el.btnBiosAuto.classList.toggle('is-active', state.autoMode && state.autoStrategy === 'bios');
    document.querySelectorAll('[data-speed]').forEach((btn) => {
      const active = !state.autoMode && Number(btn.dataset.speed) === Math.round(state.targetSpeed);
      btn.classList.toggle('is-active', active);
    });

    // CPU metrics
    el.cpuModel.textContent = s.cpuName || 'Intel Core i7-12700H';
    if (s.cpuTemp != null) {
      el.cpuTemp.textContent = String(s.cpuTemp);
      const cls = tempClass(s.cpuTemp);
      el.cpuTemp.className = `metric-temp ${cls}`;
      el.cpuTempBar.className = `bar-fill ${cls}`;
      el.cpuTempBar.style.width = `${Math.min(100, Math.max(4, s.cpuTemp))}%`;
    } else {
      el.cpuTemp.textContent = '—';
      el.cpuTempBar.style.width = '0%';
    }
    el.cpuLoad.textContent = `${Math.round(s.cpuLoad ?? 0)}%`;

    // GPU metrics
    el.gpuModel.textContent = s.gpuName || 'RTX 3070 Ti Laptop';
    if (s.gpuTemp != null) {
      el.gpuTemp.textContent = String(s.gpuTemp);
      const cls = tempClass(s.gpuTemp);
      el.gpuTemp.className = `metric-temp ${cls}`;
      el.gpuTempBar.className = `bar-fill ${cls}`;
      el.gpuTempBar.style.width = `${Math.min(100, Math.max(4, s.gpuTemp))}%`;
    } else {
      el.gpuTemp.textContent = '—';
      el.gpuTempBar.style.width = '0%';
    }
    el.gpuLoad.textContent = s.gpuLoad != null ? `${Math.round(s.gpuLoad)}%` : '—%';
    el.gpuPower.textContent = s.gpuPowerW != null ? `${s.gpuPowerW.toFixed(1)} Вт` : '— Вт';
    el.gpuVram.textContent = (s.gpuVramUsedGb != null && s.gpuVramTotalGb != null)
      ? `${s.gpuVramUsedGb.toFixed(1)}/${s.gpuVramTotalGb.toFixed(0)} ГБ`
      : '—';

    // RAM metrics
    el.ramPct.textContent = `${Math.round(s.ramPercent ?? 0)}`;
    el.ramBar.style.width = `${Math.min(100, Math.max(2, s.ramPercent ?? 0))}%`;
    el.ramUsed.textContent = `${(s.ramUsedGb ?? 0).toFixed(1)} ГБ`;
    el.ramTotal.textContent = `${(s.ramTotalGb ?? 0).toFixed(0)} ГБ`;

    // Thermal curve & extra sensors
    el.curveMeta.textContent = `Пик: ${Math.round(state.effectiveTemp)} °C → ${visualSpeed}%`;
    renderCurve(state.curvePoints, state.effectiveTemp, visualSpeed);
    el.th1.textContent = s.thermal1 != null ? `${s.thermal1}°C` : '—';
    el.th2.textContent = s.thermal2 != null ? `${s.thermal2}°C` : '—';
    el.th3.textContent = s.thermal3 != null ? `${s.thermal3}°C` : '—';

    // Diagnostics drawer
    el.dElevated.textContent = s.isElevated ? 'Да (UAC)' : 'Нет';
    el.dWmiStatus.textContent = s.wmiStatus || '—';
    el.dRawCpuDuty.textContent = String(s.rawCpuDuty ?? '—');
    el.dRawGpuDuty.textContent = String(s.rawGpuDuty ?? '—');
    el.dAutoFixed.textContent = `${s.rawAutoStatus ?? '—'} / ${s.rawFixedStatus ?? '—'}`;
    el.dFixedSpeed.textContent = s.rawFixedSpeed != null ? String(s.rawFixedSpeed) : '—';
    el.dRpm12.textContent = `${s.fan1Rpm ?? 0} / ${s.fan2Rpm ?? 0}`;
    el.dRpm34.textContent = `${s.fan3Rpm ?? 0} / ${s.fan4Rpm ?? 0}`;
    el.dAppliedRaw.textContent = String(s.appliedRawSpeed ?? 0);
    el.dGpuWmi.textContent = s.gpuTempWmi != null ? `${s.gpuTempWmi} °C` : '—';
    el.chkRestoreAuto.checked = s.restoreAutoOnExit !== false;

    if (s.lastError) {
      el.dErrorBox.hidden = false;
      el.dErrorBox.textContent = s.lastError;
    } else {
      el.dErrorBox.hidden = true;
    }

    document.querySelectorAll('[data-scale]').forEach((b) => b.classList.toggle('is-active', b.dataset.scale === state.dutyScale));
    document.querySelectorAll('[data-method]').forEach((b) => b.classList.toggle('is-active', b.dataset.method === state.controlMethod));
  }

  function profileLabel(p) {
    if (p === 'quiet') return 'Тихий';
    if (p === 'turbo') return 'Турбо';
    return 'Баланс';
  }

  // ---- Interactive Events ----
  let sendTimer = null;
  function emitSpeedDebounced(val) {
    if (sendTimer) clearTimeout(sendTimer);
    sendTimer = setTimeout(() => {
      sendCommand({ type: 'setSpeed', speed: val });
    }, 55);
  }

  el.speedSlider.addEventListener('pointerdown', () => { state.isDragging = true; });
  window.addEventListener('pointerup', () => {
    if (state.isDragging) {
      state.isDragging = false;
      state.lastDragTs = Date.now();
      sendCommand({ type: 'setSpeed', speed: state.targetSpeed });
    }
  });

  el.speedSlider.addEventListener('input', () => {
    const val = Number(el.speedSlider.value);
    state.targetSpeed = val;
    state.autoMode = false;
    state.lastDragTs = Date.now();
    // Instant turbine spin response while dragging!
    cpuTurbine.targetSpeed = val;
    gpuTurbine.targetSpeed = val;
    updateSliderVisual(val);
    el.autoToggle.classList.remove('is-on');
    el.autoToggle.setAttribute('aria-checked', 'false');
    el.modeLabel.textContent = 'РУЧНОЙ';
    el.modeLabel.classList.add('is-manual');
    el.throttleHint.textContent = 'Ручной режим — ползунок задаёт реальные обороты';
    el.fan1Duty.textContent = `${val}%`;
    el.fan2Duty.textContent = `${val}%`;
    renderCurve(state.curvePoints, state.effectiveTemp, val);
    emitSpeedDebounced(val);
  });

  el.autoToggle.addEventListener('click', () => {
    const next = !state.autoMode;
    state.autoMode = next;
    el.autoToggle.classList.toggle('is-on', next);
    el.autoToggle.setAttribute('aria-checked', String(next));
    el.modeLabel.textContent = next ? 'АВТО' : 'РУЧНОЙ';
    el.modeLabel.classList.toggle('is-manual', !next);
    sendCommand({ type: 'setAutoMode', autoMode: next });
  });

  el.alertAction.addEventListener('click', () => {
    sendCommand({ type: 'setAutoMode', autoMode: true });
  });

  document.querySelectorAll('[data-profile]').forEach((btn) => {
    btn.addEventListener('click', () => {
      sendCommand({ type: 'setAutoProfile', autoProfile: btn.dataset.profile });
    });
  });

  el.btnBiosAuto.addEventListener('click', () => {
    sendCommand({ type: 'setAutoMode', autoMode: true });
    sendCommand({ type: 'setAutoStrategy', autoStrategy: 'bios' });
  });

  document.querySelectorAll('[data-speed]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const val = Number(btn.dataset.speed);
      state.targetSpeed = val;
      state.autoMode = false;
      state.lastDragTs = Date.now();
      cpuTurbine.targetSpeed = val;
      gpuTurbine.targetSpeed = val;
      updateSliderVisual(val);
      sendCommand({ type: 'setSpeed', speed: val });
    });
  });

  // Diagnostics drawer
  function openDrawer() {
    el.drawerBackdrop.hidden = false;
    el.diagDrawer.classList.add('is-open');
    el.diagDrawer.setAttribute('aria-hidden', 'false');
  }

  function closeDrawer() {
    el.drawerBackdrop.hidden = true;
    el.diagDrawer.classList.remove('is-open');
    el.diagDrawer.setAttribute('aria-hidden', 'true');
  }

  el.btnDiagnostics.addEventListener('click', openDrawer);
  el.btnCloseDrawer.addEventListener('click', closeDrawer);
  el.drawerBackdrop.addEventListener('click', closeDrawer);
  window.addEventListener('keydown', (e) => { if (e.key === 'Escape') closeDrawer(); });

  document.querySelectorAll('[data-scale]').forEach((btn) => {
    btn.addEventListener('click', () => sendCommand({ type: 'setDutyScale', dutyScale: btn.dataset.scale }));
  });
  document.querySelectorAll('[data-method]').forEach((btn) => {
    btn.addEventListener('click', () => sendCommand({ type: 'setControlMethod', controlMethod: btn.dataset.method }));
  });
  el.chkRestoreAuto.addEventListener('change', () => {
    sendCommand({ type: 'setRestoreAutoOnExit', restoreAutoOnExit: el.chkRestoreAuto.checked });
  });
  el.btnReconnect.addEventListener('click', () => sendCommand({ type: 'reconnect' }));
  el.btnResetBios.addEventListener('click', () => sendCommand({ type: 'resetAuto' }));

  // Initial visual draw
  updateSliderVisual(45);
  renderCurve(state.curvePoints, 48, 45);

  if (hasWebViewBridge) {
    window.chrome.webview.addEventListener('message', (event) => {
      if (event && event.data) {
        applySnapshot(event.data);
      }
    });
  } else {
    // Preview mode when opened directly in a normal browser for layout verification
    let tick = 0;
    const sim = () => {
      tick++;
      const tCpu = Math.round(52 + Math.sin(tick / 4) * 6);
      const tGpu = Math.round(49 + Math.cos(tick / 5) * 4);
      const peak = Math.max(tCpu, tGpu);
      const spd = state.autoMode ? Math.round(28 + (peak - 40) * 1.3) : state.targetSpeed;
      applySnapshot({
        deviceName: 'GIGABYTE AORUS 17 XE4',
        cpuName: 'Intel Core i7-12700H',
        gpuName: 'RTX 3070 Ti Laptop',
        isElevated: true,
        wmiAvailable: true,
        wmiStatus: 'GB_WMIACPI (preview)',
        autoMode: state.autoMode,
        autoStrategy: state.autoStrategy,
        autoProfile: state.autoProfile,
        targetSpeed: spd,
        appliedRawSpeed: Math.round(spd * 2.29),
        dutyScale: state.dutyScale,
        controlMethod: state.controlMethod,
        restoreAutoOnExit: true,
        cpuTemp: tCpu,
        gpuTemp: tGpu,
        gpuTempWmi: tGpu,
        thermal1: tCpu - 2,
        thermal2: tGpu,
        thermal3: 41,
        effectiveTemp: peak,
        cpuLoad: 18 + Math.round(Math.abs(Math.sin(tick / 3)) * 16),
        gpuLoad: 4,
        gpuPowerW: 11.4,
        gpuVramUsedGb: 6.8,
        gpuVramTotalGb: 8.0,
        ramUsedGb: 21.4,
        ramTotalGb: 64.0,
        ramPercent: 33.4,
        fan1Rpm: Math.round(spd * 48),
        fan2Rpm: Math.round(spd * 45),
        fan3Rpm: 0,
        fan4Rpm: 0,
        cpuDutyPct: spd,
        gpuDutyPct: Math.max(0, spd - 2),
        rawCpuDuty: Math.round(spd * 2.29),
        rawGpuDuty: Math.round(spd * 2.24),
        rawAutoStatus: state.autoMode ? 1 : 0,
        rawFixedStatus: state.autoMode ? 0 : 1,
        rawFixedSpeed: Math.round(spd * 2.29),
        curvePoints: state.curvePoints,
        thermalWarning: peak >= 88,
      });
    };
    sim();
    setInterval(sim, 1200);
  }
})();
