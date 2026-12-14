namespace TranslationPortal.Tests.Support;

/// <summary>
/// Page script for contrast checks, loaded after <see cref="ControlCensus.Inspection"/>: <c>tpContrast</c> composites an
/// element's own and inherited paint (pointer layers and tints included) and measures WCAG contrast of words, focus
/// rings, switch knobs and edges, slider tracks and fills, and placeholders against what lies under them, as drawn now.
/// </summary>
internal static class ContrastInspection
{
    public const string Script = """
        window.tpContrast = (() => {
          function rgba(text) {
            const parts = (String(text).match(/rgba?\(([^)]*)\)/) || [])[1];
            if (!parts) return null;
            const [r, g, b, a = 1] = parts.split(/[ ,\/]+/).filter(Boolean).map(Number);
            return [r, g, b, a];
          }
          let probe = null;
          // A colour as the browser computes it, from a token's value or a custom property's.
          function resolve(value) {
            if (!probe) { probe = document.createElement('i'); probe.hidden = true; document.body.append(probe); }
            probe.style.color = '';
            probe.style.color = value;
            return rgba(getComputedStyle(probe).color);
          }
          const token = name => resolve(getComputedStyle(document.documentElement).getPropertyValue(name).trim());
          const same = (a, b) => !!a && !!b && a.slice(0, 3).join() === b.slice(0, 3).join();
          const over = (top, under) => top ? [0, 1, 2].map(i => top[i] * top[3] + under[i] * (1 - top[3])).concat(1) : under;
          function channel(v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
          const luminance = c => 0.2126 * channel(c[0]) + 0.7152 * channel(c[1]) + 0.0722 * channel(c[2]);
          function ratio(a, b) {
            const [high, low] = [luminance(a), luminance(b)].sort((x, y) => y - x);
            return (high + 0.05) / (low + 0.05);
          }
          // An element's own paint, bottom first: its colour, then each gradient's leading stop (a pointer layer is one
          // colour twice; an active row's tint is strongest where its words begin).
          function layers(element) {
            const style = getComputedStyle(element);
            const found = [rgba(style.backgroundColor)];
            const images = style.backgroundImage.match(/linear-gradient\((?:[^()]|\([^()]*\))*\)/g) || [];
            for (const image of images.reverse()) found.push(rgba((image.match(/rgba?\([^)]*\)/) || [])[0]));
            return found.filter(layer => layer && layer[3] > 0);
          }
          function under(element) {
            const chain = [];
            for (let at = element; at; at = at.parentElement) chain.unshift(at);
            let colour = [255, 255, 255, 1];
            for (const at of chain) {
              const opacity = Number(getComputedStyle(at).opacity);
              for (const layer of layers(at)) colour = over([layer[0], layer[1], layer[2], layer[3] * opacity], colour);
            }
            return colour;
          }
          function inkOn(ink, element) {
            const back = under(element);
            return ratio(over([ink[0], ink[1], ink[2], ink[3] * Number(getComputedStyle(element).opacity)], back), back);
          }
          const shown = element => element.getClientRects().length > 0 && getComputedStyle(element).visibility === 'visible' && !element.closest('[inert], [hidden]');
          function keyOf(element) {
            if (element.id) return '#' + element.id;
            const holder = element.closest('[id]');
            return (holder ? '#' + holder.id + ' ' : '') + element.tagName.toLowerCase() + [...element.classList].map(name => '.' + name).join('');
          }
          const centre = element => { const box = element.getBoundingClientRect(); return { x: box.left + box.width / 2, y: box.top + box.height / 2 }; };

          function depth() {
            const faults = [];
            const theme = document.documentElement.dataset.theme;
            const ladder = ['--rail', '--bg', '--header-bg', '--surface', '--surface-2', '--surface-3'];
            if (theme === 'dark') {
              for (let at = 1; at < ladder.length; at++) {
                if (!(luminance(token(ladder[at])) > luminance(token(ladder[at - 1])))) faults.push(ladder[at] + ' is not lighter than ' + ladder[at - 1]);
              }
            }
            const paints = (selector, property, name) => {
              const element = document.querySelector(selector);
              if (!element) { faults.push('No ' + selector); return; }
              const value = rgba(getComputedStyle(element)[property]);
              if (!same(value, token(name))) faults.push(selector + ' ' + property + ' ' + value + ', not ' + name + ' ' + token(name));
            };
            paints('.rail', 'backgroundColor', '--rail');
            paints('body', 'backgroundColor', '--bg');
            paints('.side-card', 'backgroundColor', '--surface');
            paints('#engine-menu .menu', 'backgroundColor', '--surface-3');
            for (const [selector, fill, ink] of [['#new-profile', '--teal-fill', '--teal-ink'], ['#confirm-profile-deletion', '--red-fill', '--red-ink']]) {
              paints(selector, 'backgroundColor', fill);
              paints(selector, 'color', ink);
              const shownRatio = ratio(token(ink), token(fill));
              if (!(shownRatio >= 4.5)) faults.push(selector + ' ink ' + shownRatio.toFixed(2) + ':1');
            }
            const white = [255, 255, 255];
            if (theme === 'light') {
              for (const ink of ['--teal-ink', '--violet-ink', '--red-ink']) if (!same(token(ink), white)) faults.push('light ' + ink + ' is not white');
            } else {
              if (!same(token('--red-ink'), white)) faults.push('dark --red-ink is not white');
              for (const [fill, ink] of [['--teal-fill', '--teal-ink'], ['--violet-fill', '--violet-ink']]) {
                const pair = ratio(token(fill), token(ink));
                if (!(luminance(token(ink)) < luminance(token(fill)) && pair >= 4.5)) faults.push('dark ' + ink + ' on ' + fill + ' ' + pair.toFixed(2) + ':1');
              }
            }
            const fillOf = id => resolve(getComputedStyle(document.getElementById(id)).getPropertyValue('--fill').trim());
            const original = document.getElementById('session-original-volume');
            for (const [id, name] of [
              ['session-outgoing-voice-volume', '--teal-fill'], ['session-incoming-voice-volume', '--violet-fill'],
              ['session-original-volume', original.classList.contains('is-amber') ? '--amber-track' : '--text-2'], ['session-monitor-volume', '--text-2'],
            ]) {
              if (!same(fillOf(id), token(name))) faults.push('#' + id + ' fills ' + fillOf(id) + ', not ' + name);
            }
            const teal = token('--teal-fill');
            const drawn = getComputedStyle(document.getElementById('session-outgoing-voice-volume')).backgroundImage;
            if (!drawn.includes('rgb(' + teal.slice(0, 3).join(', ') + ')')) faults.push('Outgoing voice slider drawn ' + drawn);
            return faults;
          }

          function focus(selector) {
            const element = [...document.querySelectorAll(selector)].find(shown);
            if (!element) return false;
            element.focus();
            return document.activeElement === element;
          }

          function ring() {
            const item = document.activeElement;
            if (!item || !item.matches('.menu-item')) return { fault: 'keyboard focus on ' + (item ? keyOf(item) : 'nothing') + ', not a menu row', key: '', style: '', width: 0, offset: 0, teal: false, inside: false, contrast: 0, x: 0, y: 0 };
            item.style.transition = 'none';
            const style = getComputedStyle(item);
            const box = item.getBoundingClientRect();
            const frame = (item.closest('.chip-menu') || item.closest('.menu')).getBoundingClientRect();
            const inside = box.left >= frame.left - 0.5 && box.right <= frame.right + 0.5 && box.top >= frame.top - 0.5 && box.bottom <= frame.bottom + 0.5;
            const colour = rgba(style.outlineColor);
            const visible = item.matches(':focus-visible') && style.outlineStyle !== 'none';
            return {
              fault: visible ? null : 'no focus ring on ' + keyOf(item), key: keyOf(item), style: style.outlineStyle,
              width: parseFloat(style.outlineWidth), offset: parseFloat(style.outlineOffset), teal: same(colour, token('--teal')),
              inside, contrast: visible ? inkOn(colour, item) : 0, ...centre(item),
            };
          }

          // Each enabled switch shown: its knob against its own track, off and on, and as it stands now.
          function knobs() {
            const found = [];
            for (const track of document.querySelectorAll('.switch-track')) {
              if (!shown(track)) continue;
              const input = track.previousElementSibling && track.previousElementSibling.matches('.switch-input') ? track.previousElementSibling : null;
              const control = input || (track.matches('button') ? track : track.closest('button, [role="switch"]')) || track;
              if (control.disabled) continue;
              track.style.transition = 'none';
              const holder = input || (track.hasAttribute('aria-checked') ? track : track.closest('[aria-checked]'));
              const read = () => inkOn(rgba(getComputedStyle(track, '::after').backgroundColor), track);
              const set = on => { if (input) input.checked = on; else holder.setAttribute('aria-checked', String(on)); };
              const was = input ? input.checked : holder.getAttribute('aria-checked') === 'true';
              const now = read();
              set(false); const off = read();
              set(true); const on = read();
              set(was);
              found.push({ key: keyOf(control), off, on, shown: now, ...centre(track) });
            }
            return found;
          }

          // An off switch's edge, in a menu row, against the row it sits on.
          function switchEdge(selector) {
            const row = document.querySelector(selector);
            const track = row.querySelector('.switch-track');
            return inkOn(rgba(getComputedStyle(track).borderTopColor), row);
          }

          // Each enabled slider shown: its unfilled track and its fill against the card it sits on.
          function sliders() {
            const found = [];
            for (const slider of document.querySelectorAll('input[type="range"]')) {
              if (!shown(slider) || slider.disabled) continue;
              // Read the looks the pointer settles on, not a frame of their 120 ms change.
              slider.style.transition = 'none';
              const style = getComputedStyle(slider);
              const card = under(slider.parentElement);
              const track = rgba(style.getPropertyValue('--slider-track').trim());
              const fill = resolve(style.getPropertyValue('--fill').trim());
              const box = slider.getBoundingClientRect();
              // Both colours must be what the track is drawn with, not only what its properties hold.
              const drawn = [track, fill].every(colour => style.backgroundImage.includes('rgb(' + colour.slice(0, 3).join(', ') + ')'));
              found.push({
                key: keyOf(slider), track: drawn ? ratio(track, card) : 0, fill: drawn ? ratio(fill, card) : 0,
                trackLuminanceStep: Math.abs(luminance(track) - luminance(token('--edge-rest'))),
                height: box.height, size: style.backgroundSize, ...centre(slider),
              });
            }
            return found;
          }

          function audibleOwnVoice() {
            const slider = document.getElementById('session-original-volume');
            const had = slider.classList.contains('is-amber');
            slider.classList.add('is-amber');
            const fill = resolve(getComputedStyle(slider).getPropertyValue('--fill').trim());
            const shownRatio = ratio(fill, under(slider.parentElement));
            if (!had) slider.classList.remove('is-amber');
            const faults = [];
            if (!same(fill, token('--amber-track'))) faults.push('#session-original-volume audible fills ' + fill);
            if (!(shownRatio >= 3)) faults.push('#session-original-volume audible fill ' + shownRatio.toFixed(2) + ':1');
            return faults;
          }

          // Every editable field's placeholder against the field.
          function placeholders() {
            const faults = [];
            const read = new Set();
            for (const field of document.querySelectorAll('input[placeholder], textarea[placeholder]')) {
              if (!field.placeholder) continue;
              read.add(field.id);
              const hint = getComputedStyle(field, '::placeholder');
              const ink = rgba(hint.color);
              const shownRatio = inkOn([ink[0], ink[1], ink[2], ink[3] * Number(hint.opacity)], field);
              if (!(shownRatio >= 4.5)) faults.push(keyOf(field) + ' placeholder ' + shownRatio.toFixed(2) + ':1');
            }
            for (const id of ['profile-context', 'profile-voice-style', 'gemini-key', 'transcript-type-input']) if (!read.has(id)) faults.push('No placeholder read on #' + id);
            return faults;
          }

          // Brings a measured switch or slider into its scroller's view.
          function reveal(key) {
            const element = [...document.querySelectorAll('.switch-track, input[type="range"], .switch-input, button, [role="switch"]')].find(found => keyOf(found) === key);
            element.scrollIntoView({ block: 'center', inline: 'nearest' });
            return true;
          }

          // A control's centre, its pointer looks read as they settle rather than a frame of their 120 ms change.
          function spot(selector) {
            const element = [...document.querySelectorAll(selector)].find(shown);
            if (element) element.style.transition = 'none';
            return element ? centre(element) : null;
          }

          function words(selector) {
            return [...document.querySelectorAll(selector)].filter(element => shown(element) && element.textContent.trim())
              .map(element => ({ key: keyOf(element), text: element.textContent.trim().slice(0, 40), ratio: inkOn(rgba(getComputedStyle(element).color), element) }));
          }

          const openMenu = menu => [...document.querySelectorAll(menu)].find(shown);
          function items(menu) {
            const found = openMenu(menu);
            return found ? [...found.querySelectorAll('.menu-item')].filter(shown).length : 0;
          }
          // Marks the open menu's item at an index, so the pointer and the reading find that one alone.
          function mark(menu, at) {
            for (const marked of document.querySelectorAll('[data-measured]')) delete marked.dataset.measured;
            const item = [...openMenu(menu).querySelectorAll('.menu-item')].filter(shown)[at];
            item.dataset.measured = '';
            return true;
          }

          return { depth, focus, ring, knobs, switchEdge, sliders, audibleOwnVoice, placeholders, reveal, spot, words, items, mark };
        })();
        """;
}
