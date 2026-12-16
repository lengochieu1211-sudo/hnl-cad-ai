;;; HNL Tool - Layout Optimizer & PDF Manager v1.1.0 TEST
;;; AutoCAD 2023 Windows, LISPSYS=1 recommended. No external dependencies.
;;; Primary command: LTO. Legacy commands open the same dashboard.
(vl-load-com)

(defun hnl-lto:msg (s)
  (if hnl-lto:*dashboard-active* (setq hnl-lto:*dashboard-status* s))
  (princ (strcat "\nHNL Tool - " s)))
(defun hnl-lto:doc () (vla-get-ActiveDocument (vlax-get-acad-object)))
(defun hnl-lto:try (fn args) (vl-catch-all-apply fn args))
(defun hnl-lto:ok (v) (not (vl-catch-all-error-p v)))
(defun hnl-lto:get (obj prop / v)
  (setq v (hnl-lto:try 'vlax-get-property (list obj prop)))
  (if (hnl-lto:ok v) v nil))
(defun hnl-lto:str (v) (if (= (type v) 'STR) v (if v (vl-princ-to-string v) "?")))
(defun hnl-lto:rows (/ x rows)
  ;; row = (taborder name handle device media style plotstyle-display)
  (vlax-for x (vla-get-Layouts (hnl-lto:doc))
    (if (= (vla-get-ModelType x) :vlax-false)
      (setq rows (cons (list (vla-get-TabOrder x) (vla-get-Name x)
        (vla-get-Handle x) (hnl-lto:str (hnl-lto:get x 'ConfigName))
        (hnl-lto:str (hnl-lto:get x 'CanonicalMediaName))
        (hnl-lto:str (hnl-lto:get x 'StyleSheet))
        (hnl-lto:get x 'ShowPlotStyles)) rows))))
  (vl-sort rows '(lambda (a b) (< (car a) (car b)))))
(defun hnl-lto:var (name / v)
  (setq v (hnl-lto:try 'getvar (list name)))
  (if (hnl-lto:ok v) v nil))
(defun hnl-lto:putvar (name val / r)
  (setq r (hnl-lto:try 'setvar (list name val)))
  (if (hnl-lto:ok r) T
    (progn (hnl-lto:msg (strcat "Kh\U+00F4ng \U+0111\U+1EB7t \U+0111\U+01B0\U+1EE3c " name ": " (vl-catch-all-error-message r))) nil)))

;; Profile settings: shared backup in VL blackboard; no per-DWG contamination.
;; Entry = (name original last-applied). No permanent registry writes.
(defun hnl-lto:profile-key ()
  (strcat "HNL_LTO_100_" (getvar "ACADVER") "_" (hnl-lto:str (hnl-lto:var "CPROFILE"))))
(defun hnl-lto:backup-get (key)
  (cdr (assoc key (vl-bb-ref 'hnl-lto-profile-backups))))
(defun hnl-lto:backup-put (key value / all rec)
  (setq all (vl-bb-ref 'hnl-lto-profile-backups) rec (assoc key all))
  (vl-bb-set 'hnl-lto-profile-backups (cons (cons key value) (vl-remove rec all))))
(defun hnl-lto:fast (cache / key bak pair old rec new)
  (setq key (hnl-lto:profile-key) bak (hnl-lto:backup-get key))
  (foreach pair (list (cons "LAYOUTREGENCTL" cache) (cons "FILETABPREVIEW" 0) (cons "FILETABTHUMBHOVER" 0))
    (setq old (hnl-lto:var (car pair)) rec (assoc (car pair) bak))
    (cond
      ((null old) (hnl-lto:msg (strcat "Kh\U+00F4ng h\U+1ED7 tr\U+1EE3: " (car pair))))
      ((and rec (/= old (caddr rec)))
       (hnl-lto:msg (strcat "B\U+1ECF qua thay \U+0111\U+1ED5i ngo\U+00E0i HNL: " (car pair))))
      ((= old (cdr pair)) nil)
      ((hnl-lto:putvar (car pair) (cdr pair))
       (hnl-lto:msg (strcat (car pair) ": " (itoa old) " -> " (itoa (cdr pair))))
       (setq new (list (car pair) (if rec (cadr rec) old) (cdr pair)))
       (setq bak (cons new (vl-remove rec bak)))
       (hnl-lto:backup-put key bak))))
  (hnl-lto:msg "\U+0110\U+00E3 x\U+1EED l\U+00FD c\U+1EA5u h\U+00ECnh cache/preview; d\U+00F9ng LTO > Kh\U+00F4i ph\U+1EE5c \U+0111\U+1EC3 ho\U+00E0n t\U+00E1c trong phi\U+00EAn CAD."))
(defun hnl-lto:restore-profile (/ key bak rec remaining cur)
  (setq key (hnl-lto:profile-key) bak (hnl-lto:backup-get key))
  (foreach rec bak
    (setq cur (hnl-lto:var (car rec)))
    (cond ((equal cur (cadr rec)) nil)
      ((not (equal cur (caddr rec)))
       (hnl-lto:msg (strcat "Gi\U+1EEF thay \U+0111\U+1ED5i b\U+00EAn ngo\U+00E0i HNL: " (car rec)))
       (setq remaining (cons rec remaining)))
      ((not (hnl-lto:putvar (car rec) (cadr rec)))
       (setq remaining (cons rec remaining)))))
  (hnl-lto:backup-put key remaining))

;; Display-only backup is document-local. Handle prevents rename ambiguity.
(defun hnl-lto:display-off (/ x h r old)
  (if (null hnl-lto:*display*) (setq hnl-lto:*display* nil))
  (vlax-for x (vla-get-Layouts (hnl-lto:doc))
    (if (= (vla-get-ModelType x) :vlax-false)
      (progn
        (setq h (vla-get-Handle x) old (hnl-lto:get x 'ShowPlotStyles))
        (if (and (equal old :vlax-true) (not (assoc h hnl-lto:*display*)))
          (progn
            (setq r (hnl-lto:try 'vla-put-ShowPlotStyles (list x :vlax-false)))
            (if (hnl-lto:ok r)
              (setq hnl-lto:*display* (cons (cons h old) hnl-lto:*display*))
              (hnl-lto:msg (strcat "Kh\U+00F4ng \U+0111\U+1ED5i hi\U+1EC3n th\U+1ECB: " (vla-get-Name x)))))))))
  (hnl-lto:msg "\U+0110\U+00E3 x\U+1EED l\U+00FD Display Plot Styles; kh\U+00F4ng \U+0111\U+1ED5i CTB/STB ho\U+1EB7c Plot with plot styles."))
(defun hnl-lto:restore-display (/ x h rec remaining r)
  (setq remaining hnl-lto:*display*)
  (vlax-for x (vla-get-Layouts (hnl-lto:doc))
    (if (setq rec (assoc (vla-get-Handle x) remaining))
      (progn
        (setq r (hnl-lto:try 'vla-put-ShowPlotStyles (list x (cdr rec))))
        (if (hnl-lto:ok r) (setq remaining (vl-remove rec remaining))
          (hnl-lto:msg (strcat "Kh\U+00F4ng kh\U+00F4i ph\U+1EE5c \U+0111\U+01B0\U+1EE3c: " (vla-get-Name x)))))))
  (setq hnl-lto:*display* remaining)
  (if remaining (hnl-lto:msg "C\U+00F2n b\U+1EA3n ghi ch\U+01B0a kh\U+00F4i ph\U+1EE5c (Layout \U+0111\U+00E3 x\U+00F3a ho\U+1EB7c l\U+1ED7i COM).")))
(defun hnl-lto:audit (/ rows ss i e n counts old row)
  (setq rows (hnl-lto:rows) ss (ssget "_X" '((0 . "VIEWPORT"))) i 0)
  (if ss (repeat (sslength ss)
    (setq e (entget (ssname ss i)) i (1+ i) n (cdr (assoc 410 e)))
    (if (and n (numberp (cdr (assoc 69 e))) (> (cdr (assoc 69 e)) 1))
      (progn (setq old (assoc n counts))
        (setq counts (cons (cons n (1+ (if old (cdr old) 0))) (vl-remove old counts)))))))
  (hnl-lto:msg (strcat "S\U+1ED1 Layout: " (itoa (length rows)) " | Cache: " (hnl-lto:str (hnl-lto:var "LAYOUTREGENCTL"))))
  (foreach row rows
    (princ (strcat "\n  " (itoa (car row)) ". " (cadr row) " | VP="
      (itoa (if (assoc (cadr row) counts) (cdr (assoc (cadr row) counts)) 0))
      " | " (nth 3 row) " | " (nth 4 row) " | " (nth 5 row)
      " | Display=" (if (equal (nth 6 row) :vlax-true) "ON" (if (equal (nth 6 row) :vlax-false) "OFF" "?")))))
  (hnl-lto:msg "VP l\U+00E0 s\U+1ED1 viewport gi\U+1EA5y (kh\U+00F4ng g\U+1ED3m viewport n\U+1EC1n); ch\U+01B0a \U+0111o \U+0111\U+1ED9 ph\U+1EE9c t\U+1EA1p Model ho\U+1EB7c ki\U+1EC3m tra \U+0111\U+01B0\U+1EDDng d\U+1EABn PC3/CTB.")
  (princ))
(defun hnl-lto:elapsed (a b / d)
  (setq d (- (float b) (float a))) (if (< d 0.0) (+ d 4294967296.0) d))
(defun hnl-lto:benchmark (approved / *error* orig row a b r total count)
  (defun *error* (m)
    (if orig (hnl-lto:try 'setvar (list "CTAB" orig)))
    (if m (hnl-lto:msg m)) (princ))
  (if (and (= 0 (getvar "TILEMODE")) (> (getvar "CVPORT") 1))
    (hnl-lto:msg "H\U+00E3y tho\U+00E1t viewport v\U+1EC1 Paper Space tr\U+01B0\U+1EDBc khi \U+0111o.")
    (progn
      (if (not approved) (initget "Yes No"))
      (if (or approved (= "Yes" (getkword "\n\U+0110o hai l\U+01B0\U+1EE3t chuy\U+1EC3n t\U+1EA5t c\U+1EA3 Layout? C\U+00F3 th\U+1EC3 m\U+1EA5t th\U+1EDDi gian [Yes/No] <No>: ")))
        (progn
          (setq orig (getvar "CTAB"))
          (repeat 2
            (setq total 0.0 count 0)
            (foreach row (hnl-lto:rows)
              (if (/= (getvar "CTAB") (cadr row))
                (progn (setq a (getvar "MILLISECS") r (hnl-lto:try 'setvar (list "CTAB" (cadr row))) b (getvar "MILLISECS"))
                  (if (hnl-lto:ok r)
                    (progn (setq total (+ total (hnl-lto:elapsed a b)) count (1+ count))
                      (princ (strcat "\n  " (cadr row) " | " (rtos (/ (hnl-lto:elapsed a b) 1000.0) 2 3) " s")))
                    (hnl-lto:msg (strcat "Kh\U+00F4ng chuy\U+1EC3n \U+0111\U+01B0\U+1EE3c: " (cadr row)))))))
            (if (> count 0) (hnl-lto:msg (strcat "Trung b\U+00ECnh l\U+01B0\U+1EE3t \U+0111o: " (rtos (/ total count 1000.0) 2 3) " s"))))
          (if (hnl-lto:putvar "CTAB" orig) (setq orig nil))
          (hnl-lto:msg "\U+0110o th\U+1EDDi gian setvar CTAB, kh\U+00F4ng bao g\U+1ED3m to\U+00E0n b\U+1ED9 th\U+1EDDi gian GPU v\U+1EBD xong.")))))
  (princ))

;; Unified dashboard. All ui_* variables are dynamically scoped in LTO.
(defun hnl-lto:dcl-lines ()
  (list
;; DCL BEGIN
"hnl_lto_main : dialog { label = \"HNL Tool - Layout & PDF Manager v1.1\";"
"  : text { key = \"dwg\"; width = 102; }"
"  : boxed_column { label = \"1. Danh s\\U+00E1ch Layout - Th\\U+1EE9 t\\U+1EF1 xu\\U+1EA5t PDF\";"
"    : row { : edit_box { key = \"search\"; label = \"T\\U+00ECm:\"; edit_width = 30; } : button { key = \"find\"; label = \"L\\U+1ECDc\"; fixed_width = true; } : button { key = \"clear\"; label = \"X\\U+00F3a l\\U+1ECDc\"; fixed_width = true; } : popup_list { key = \"filter\"; label = \"Hi\\U+1EC7n:\"; edit_width = 25; } }"
"    : text { label = \"C\\U+1ED9t: STT | T\\U+00EAn Layout | VP | Kh\\U+1ED5 gi\\U+1EA5y (CAD) | M\\U+00E1y in | CTB/STB | Ki\\U+1EC3m tra\"; }"
"    : list_box { key = \"sheets\"; width = 104; height = 13; multiple_select = true; fixed_width_font = true; tabs = \"5 27 32 53 75 91\"; tab_truncate = true; }"
"    : row { : button { key = \"all\"; label = \"Ch\\U+1ECDn h\\U+1EBFt\"; } : button { key = \"visible\"; label = \"Ch\\U+1EC9 ch\\U+1ECDn ph\\U+1EA7n l\\U+1ECDc\"; } : button { key = \"none\"; label = \"B\\U+1ECF h\\U+1EBFt\"; } : button { key = \"up\"; label = \"L\\U+00EAn\"; } : button { key = \"down\"; label = \"Xu\\U+1ED1ng\"; } : button { key = \"reset\"; label = \"Theo tab\"; } : button { key = \"reverse\"; label = \"\\U+0110\\U+1EA3o th\\U+1EE9 t\\U+1EF1\"; } }"
"    : text { key = \"count\"; width = 102; }"
"    : text { key = \"detail1\"; width = 102; }"
"    : text { key = \"detail2\"; width = 102; }"
"    : row { : button { key = \"goto\"; label = \"M\\U+1EDF Layout\"; } : button { key = \"model\"; label = \"V\\U+1EC1 Model\"; } : button { key = \"refresh\"; label = \"L\\U+00E0m m\\U+1EDBi\"; } : button { key = \"audit\"; label = \"Audit (F2)\"; } }"
"  }"
"  : row {"
"    : boxed_column { label = \"2. T\\U+0103ng t\\U+1ED1c Layout\";"
"      : text { key = \"cache\"; width = 46; }"
"      : row { : button { key = \"balance\"; label = \"C\\U+00E2n b\\U+1EB1ng (1)\"; } : button { key = \"fast\"; label = \"Nhanh (2)\"; } : button { key = \"lowram\"; label = \"\\U+00CDt RAM (0)\"; } }"
"      : toggle { key = \"allow_display\"; label = \"Cho ph\\U+00E9p t\\U+1EAFt hi\\U+1EC3n th\\U+1ECB n\\U+00E9t in DWG\"; }"
"      : row { : button { key = \"display\"; label = \"T\\U+1EAFt hi\\U+1EC3n th\\U+1ECB\"; } : button { key = \"restore\"; label = \"Kh\\U+00F4i ph\\U+1EE5c\"; } }"
"      : button { key = \"test\"; label = \"\\U+0110o t\\U+1ED1c \\U+0111\\U+1ED9 2 l\\U+01B0\\U+1EE3t (F2)\"; }"
"      : text { label = \"Kh\\U+00F4i ph\\U+1EE5c trong phi\\U+00EAn CAD; \\U+0111o c\\U+00F3 th\\U+1EC3 l\\U+00E2u.\"; }"
"    }"
"    : boxed_column { label = \"3. Xu\\U+1EA5t PDF / B\\U+1ED9 h\\U+1ED3 s\\U+01A1\";"
"      : radio_column { key = \"mode\"; : radio_button { key = \"merge\"; label = \"G\\U+1ED9p PDF nhi\\U+1EC1u trang\"; } : radio_button { key = \"split\"; label = \"T\\U+00E1ch PDF t\\U+1EEBng Layout\"; } }"
"      : popup_list { key = \"quality\"; label = \"Ch\\U+1EA5t l\\U+01B0\\U+1EE3ng:\"; edit_width = 28; }"
"      : toggle { key = \"bookmark\"; label = \"Bookmark theo t\\U+00EAn trang\"; }"
"      : toggle { key = \"layers\"; label = \"Gi\\U+1EEF th\\U+00F4ng tin Layer\"; }"
"      : row { : button { key = \"save\"; label = \"L\\U+01B0u DSD\"; } : button { key = \"load\"; label = \"M\\U+1EDF DSD\"; } : button { key = \"native\"; label = \"Publish g\\U+1ED1c\"; } }"
"      : text { label = \"Gi\\U+1EEF Page Setup g\\U+1ED1c; ki\\U+1EC3m tra kh\\U+1ED5 gi\\U+1EA5y.\"; }"
"    }"
"  }"
"  : text { key = \"status\"; width = 102; }"
"  errtile;"
"  : row { : button { key = \"accept\"; label = \"Xu\\U+1EA5t PDF \\U+0111\\U+00E3 ch\\U+1ECDn\"; is_default = true; } : button { key = \"cancel\"; label = \"\\U+0110\\U+00F3ng\"; is_cancel = true; } }"
"}"
;; DCL END
  ))
(defun hnl-lto:write-lines (path lines / fp r line)
  (setq fp (open path "w"))
  (if fp
    (progn
      (setq r (hnl-lto:try '(lambda () (foreach line lines (write-line line fp))) nil))
      (close fp) (hnl-lto:ok r))))
(defun hnl-lto:read-lines (path / fp line out)
  (if (setq fp (open path "r"))
    (progn (while (setq line (read-line fp)) (setq out (cons line out))) (close fp) (reverse out))))
(defun hnl-lto:indices (s / i c n out)
  ;; Parse only digits, no READ/EVAL of UI strings.
  (setq i 1 n "")
  (repeat (strlen s)
    (setq c (substr s i 1) i (1+ i))
    (cond ((wcmatch c "#") (setq n (strcat n c)))
      ((/= n "") (setq out (cons (atoi n) out) n ""))))
  (if (/= n "") (setq out (cons (atoi n) out)))
  (reverse out))
(defun hnl-lto:idxstr (xs / s x)
  (setq s "") (foreach x xs (setq s (strcat s (if (= s "") "" " ") (itoa x)))) s)
(defun hnl-lto:allidx (rows / i out)
  (setq i 0) (repeat (length rows) (setq out (cons i out) i (1+ i))) (reverse out))
(defun hnl-lto:pick (rows ids / i out x)
  (setq i 0) (foreach x rows (if (member i ids) (setq out (cons x out))) (setq i (1+ i))) (reverse out))
(defun hnl-lto:swap (xs i j / k out x a b)
  (setq k 0 a (nth i xs) b (nth j xs))
  (foreach x xs (setq out (cons (cond ((= k i) b) ((= k j) a) (T x)) out) k (1+ k))) (reverse out))
;; Queue order and selection are independent of filter and tab order.
;; ui_* variables are dynamically scoped to one dashboard invocation.
(defun hnl-lto:handles (rows) (mapcar 'caddr rows))
(defun hnl-lto:by-handle (h rows / found row)
  (foreach row rows (if (equal h (caddr row)) (setq found row))) found)
(defun hnl-lto:keep-handles (ids rows / out row)
  (foreach row rows (if (member (caddr row) ids) (setq out (cons (caddr row) out)))) (reverse out))
(defun hnl-lto:selected (rows ids / out row)
  (foreach row rows (if (member (caddr row) ids) (setq out (cons row out)))) (reverse out))
(defun hnl-lto:refresh-order (old fresh / out row hit seen)
  (foreach row old
    (if (setq hit (hnl-lto:by-handle (caddr row) fresh))
      (setq out (cons hit out) seen (cons (caddr hit) seen))))
  (foreach row fresh (if (not (member (caddr row) seen)) (setq out (cons row out))))
  (reverse out))
(defun hnl-lto:vp-counts (/ ss i e n old counts)
  (setq ss (ssget "_X" '((0 . "VIEWPORT"))) i 0)
  (if ss (repeat (sslength ss)
    (setq e (entget (ssname ss i)) i (1+ i) n (cdr (assoc 410 e)))
    (if (and n (numberp (cdr (assoc 69 e))) (> (cdr (assoc 69 e)) 1))
      (progn (setq old (assoc n counts))
        (setq counts (cons (cons n (1+ (if old (cdr old) 0))) (vl-remove old counts)))))))
  counts)
(defun hnl-lto:vp (row / rec) (if (setq rec (assoc (cadr row) ui_vps)) (cdr rec) 0))
(defun hnl-lto:row-status (row)
  (cond ((hnl-lto:publishable (list row)) "CHECK")
        ((not (wcmatch (strcase (nth 3 row)) "*PDF*")) "DEVICE")
        (T "--")))
(defun hnl-lto:match (row query mode / hay)
  (setq hay (strcase (strcat (cadr row) " " (nth 3 row) " " (nth 4 row) " " (nth 5 row))))
  (and (or (= query "") (vl-string-search (strcase query) hay))
    (cond ((= mode 1) (= (hnl-lto:row-status row) "CHECK"))
          ((= mode 2) (= (hnl-lto:row-status row) "DEVICE")) (T T))))
(defun hnl-lto:short (s n) (if (> (strlen s) n) (strcat (substr s 1 (- n 3)) "...") s))
(defun hnl-lto:tab-safe (s) (vl-string-translate (strcat (chr 9) (chr 10) (chr 13)) "   " s))
(defun hnl-lto:ui-capture (/ visible new h kept)
  (setq visible (hnl-lto:handles ui_visible)
        new (hnl-lto:handles (hnl-lto:pick ui_visible (hnl-lto:indices (get_tile "sheets")))))
  (foreach h ui_ids (if (not (member h visible)) (setq kept (cons h kept))))
  (setq ui_ids (hnl-lto:keep-handles (append new kept) ui_rows)))
(defun hnl-lto:ui-count (/ selected visible-count row)
  (setq selected (hnl-lto:selected ui_rows ui_ids)
        visible-count (length (hnl-lto:selected ui_visible ui_ids)))
  (set_tile "count" (strcat "T\U+1ED5ng: " (itoa (length ui_rows)) " | Hi\U+1EC7n: " (itoa (length ui_visible))
    " | Ch\U+1ECDn xu\U+1EA5t: " (itoa (length selected)) " | Ch\U+1ECDn \U+0111ang \U+1EA9n: " (itoa (- (length selected) visible-count))))
  (if (= 1 (length selected))
    (progn (setq row (car selected))
      (set_tile "detail1" (hnl-lto:short (strcat (cadr row) " | " (nth 4 row)) 100))
      (set_tile "detail2" (hnl-lto:short (strcat (nth 3 row) " | " (nth 5 row) " | Display: "
        (cond ((equal (nth 6 row) :vlax-true) "ON") ((equal (nth 6 row) :vlax-false) "OFF") (T "?"))) 100)))
    (progn (set_tile "detail1" "Ch\U+1ECDn m\U+1ED9t Layout \U+0111\U+1EC3 xem \U+0111\U+1EA7y \U+0111\U+1EE7 th\U+00F4ng tin.")
      (set_tile "detail2" "CHECK: thi\U+1EBFu c\U+1EA5u h\U+00ECnh c\U+01A1 b\U+1EA3n | DEVICE: m\U+00E1y in kh\U+00F4ng ph\U+1EA3i PDF | --: ch\U+01B0a x\U+00E1c minh PC3/CTB.")))
  (set_tile "error" ""))
(defun hnl-lto:ui-fill (/ i j row ids)
  (setq ui_visible nil i 0 j 0)
  (start_list "sheets")
  (foreach row ui_rows
    (setq i (1+ i))
    (if (hnl-lto:match row ui_query ui_filter)
      (progn
        (setq ui_visible (cons row ui_visible))
        (if (member (caddr row) ui_ids) (setq ids (cons j ids)))
        (setq j (1+ j))
        (add_list (strcat (itoa i) "\t" (hnl-lto:tab-safe (cadr row)) "\t" (itoa (hnl-lto:vp row)) "\t"
          (hnl-lto:tab-safe (nth 4 row)) "\t" (hnl-lto:tab-safe (nth 3 row)) "\t"
          (hnl-lto:tab-safe (nth 5 row)) "\t" (hnl-lto:row-status row))))))
  (end_list) (setq ui_visible (reverse ui_visible))
  (set_tile "sheets" (hnl-lto:idxstr (reverse ids))) (hnl-lto:ui-count))
(defun hnl-lto:ui-filter (clear)
  (hnl-lto:ui-capture)
  (if clear (progn (set_tile "search" "") (set_tile "filter" "0")))
  (setq ui_query (get_tile "search") ui_filter (atoi (get_tile "filter")))
  (hnl-lto:ui-fill))
(defun hnl-lto:ui-select (mode)
  (hnl-lto:ui-capture)
  (setq ui_ids (cond ((= mode 0) nil) ((= mode 1) (hnl-lto:handles ui_rows))
    (T (hnl-lto:handles ui_visible))))
  (hnl-lto:ui-fill))
(defun hnl-lto:ui-sort (mode)
  (hnl-lto:ui-capture)
  (setq ui_rows (if (= mode 0) ui_base (reverse ui_rows))) (hnl-lto:ui-fill))
(defun hnl-lto:ui-move (delta / i j)
  (hnl-lto:ui-capture)
  (cond ((or (/= ui_query "") (/= ui_filter 0)) (set_tile "error" "X\U+00F3a l\U+1ECDc tr\U+01B0\U+1EDBc khi \U+0111\U+1ED5i th\U+1EE9 t\U+1EF1 xu\U+1EA5t."))
    ((/= 1 (length ui_ids)) (set_tile "error" "Ch\U+1ECDn \U+0111\U+00FAng m\U+1ED9t Layout \U+0111\U+1EC3 \U+0111\U+1ED5i v\U+1ECB tr\U+00ED."))
    (T (setq i (vl-position (car ui_ids) (hnl-lto:handles ui_rows)) j (+ i delta))
      (if (and (>= j 0) (< j (length ui_rows)))
        (progn (setq ui_rows (hnl-lto:swap ui_rows i j)) (hnl-lto:ui-fill))
        (set_tile "error" "\U+0110\U+00E3 t\U+1EDBi \U+0111\U+1EA7u ho\U+1EB7c cu\U+1ED1i danh s\U+00E1ch.")))))
(defun hnl-lto:ui-done (code)
  (hnl-lto:ui-capture)
  (cond ((and (member code '(1 3 4)) (null ui_ids)) (set_tile "error" "H\U+00E3y ch\U+1ECDn \U+00EDt nh\U+1EA5t m\U+1ED9t Layout."))
    ((and (member code '(4 5 9)) (= 0 (getvar "TILEMODE")) (> (getvar "CVPORT") 1))
      (set_tile "error" "Tho\U+00E1t viewport v\U+1EC1 Paper Space tr\U+01B0\U+1EDBc khi chuy\U+1EC3n ho\U+1EB7c \U+0111o Layout."))
    ((and (= code 4) (/= 1 (length ui_ids))) (set_tile "error" "Ch\U+1ECDn \U+0111\U+00FAng m\U+1ED9t Layout \U+0111\U+1EC3 m\U+1EDF."))
    ((and (= code 8) (/= "1" (get_tile "allow_display"))) (set_tile "error" "C\U+1EA7n cho ph\U+00E9p thay \U+0111\U+1ED5i hi\U+1EC3n th\U+1ECB DWG tr\U+01B0\U+1EDBc."))
    ((and (= code 1) (hnl-lto:publishable (hnl-lto:selected ui_rows ui_ids)))
      (set_tile "error" "C\U+00F3 Layout thi\U+1EBFu c\U+1EA5u h\U+00ECnh m\U+00E1y in/kh\U+1ED5 gi\U+1EA5y. Ki\U+1EC3m tra Page Setup."))
    ((and (member code '(1 3)) (> (length ui_ids) (length (hnl-lto:selected ui_visible ui_ids))))
      (set_tile "error" "C\U+00F3 Layout \U+0111\U+00E3 ch\U+1ECDn \U+0111ang \U+1EA9n. X\U+00F3a l\U+1ECDc \U+0111\U+1EC3 duy\U+1EC7t to\U+00E0n b\U+1ED9 tr\U+01B0\U+1EDBc khi xu\U+1EA5t/l\U+01B0u."))
    (T (setq ui_selected (hnl-lto:selected ui_rows ui_ids) ui_split (= "1" (get_tile "split"))
        ui_quality (atoi (get_tile "quality")) ui_book (= "1" (get_tile "bookmark"))
        ui_layers (= "1" (get_tile "layers")) ui_allow "0") (done_dialog code))))
;; DSD is a native INI-style sheet list. Do not modify plot settings to publish.
(defun hnl-lto:clean-title (s / i c out)
  (setq i 1 out "") (repeat (strlen s)
    (setq c (substr s i 1) i (1+ i))
    (setq out (strcat out (if (or (< (ascii c) 32) (member c '("[" "]" "<" ">" ":" "\"" "/" "\\" "|" "?" "*"))) "_" c)))) out)
(defun hnl-lto:dsd (dwg rows pdf dir split quality book layers / lines i row res)
  (setq lines '("[DWF6Version]" "Ver=1" "[DWF6MinorVersion]" "MinorVer=1") i 0
    res (nth quality '((300 200) (600 400) (1200 600))))
  (foreach row rows
    (setq i (1+ i) lines (append lines (list
      (strcat "[DWF6Sheet:" (itoa i) "-" (hnl-lto:clean-title (cadr row)) "]")
      (strcat "DWG=" dwg) (strcat "Layout=" (cadr row)) "Setup="
      (strcat "OriginalSheetPath=" dwg) "Has Plot Port=0" "Has3DDWF=0"))))
  (append lines (list "[Target]" (if split "Type=5" "Type=6")
    (strcat "DWF=" (if split "" pdf)) (strcat "OUT=" dir) "PWD="
    "[PdfOptions]" "IncludeHyperlinks=TRUE" (strcat "CreateBookmarks=" (if book "TRUE" "FALSE"))
    "CaptureFontsInDrawing=TRUE" "ConvertTextToGeometry=FALSE"
    (strcat "VectorResolution=" (itoa (car res))) (strcat "RasterResolution=" (itoa (cadr res)))
    "[AutoCAD Block Data]" "IncludeBlockInfo=0" "BlockTmplFilePath="
    "[SheetSet Properties]" "IsSheetSet=FALSE" "IsHomogeneous=FALSE" "SheetSet Name=" "NoOfCopies=1"
    "PlotStampOn=FALSE" "ViewFile=FALSE" "JobID=0" "SelectionSetName=" "AcadProfile=" "CategoryName=" "LogFilePath="
    (strcat "IncludeLayer=" (if layers "TRUE" "FALSE")) "LineMerge=FALSE" "CurrentPrecision="
    "PromptForDwfName=FALSE" "PwdProtectPublishedDWF=FALSE" "PromptForPwd=FALSE"
    "RepublishingMarkups=FALSE" "PublishSheetSetMetadata=FALSE" "PublishSheetMetadata=FALSE" "3DDWFOptions=0 1")))
(defun hnl-lto:badline (s) (or (vl-string-search (chr 10) s) (vl-string-search (chr 13) s)))
(defun hnl-lto:exists (p) (or (findfile p) (vl-file-directory-p p)))
(defun hnl-lto:publishable (rows / row bad)
  (foreach row rows
    (if (or (member (strcase (nth 3 row)) '("" "NONE" "?")) (member (strcase (nth 4 row)) '("" "NONE" "?")))
      (setq bad (cons (cadr row) bad)))) (reverse bad))
(defun hnl-lto:confirm-device (rows / row others)
  (foreach row rows (if (not (wcmatch (strcase (nth 3 row)) "*PDF*"))
    (setq others (cons (cadr row) others))))
  (if (null others) T
    (progn (hnl-lto:msg "M\U+1ED9t s\U+1ED1 Layout d\U+00F9ng m\U+00E1y in kh\U+00F4ng ph\U+1EA3i PDF; Publish c\U+00F3 th\U+1EC3 thay kh\U+1ED5 gi\U+1EA5y \U+0111\U+1EA7u ra:")
      (foreach row (reverse others) (princ (strcat "\n  " row)))
      (initget "Yes No")
      (= "Yes" (getkword "\nV\U+1EABn xu\U+1EA5t PDF? [Yes/No] <No>: ")))))
(defun hnl-lto:save-dwg (/ r)
  (cond ((= 0 (getvar "DWGTITLED")) (hnl-lto:msg "L\U+01B0u DWG l\U+1EA7n \U+0111\U+1EA7u tr\U+01B0\U+1EDBc khi xu\U+1EA5t.") nil)
    ((= 0 (getvar "DBMOD")) T)
    (T (initget "Yes No")
      (if (= "Yes" (getkword "\nDWG c\U+00F3 thay \U+0111\U+1ED5i. L\U+01B0u b\U+1EA3n v\U+1EBD hi\U+1EC7n t\U+1EA1i tr\U+01B0\U+1EDBc khi xu\U+1EA5t? [Yes/No] <No>: "))
        (progn (setq r (hnl-lto:try 'vla-Save (list (hnl-lto:doc))))
          (if (hnl-lto:ok r) T (progn (hnl-lto:msg (vl-catch-all-error-message r)) nil)))
        nil))))
(defun hnl-lto:publish (dsd pdf dir split n / *error* bg fd cm result files)
  (defun *error* (m)
    (if bg (hnl-lto:putvar "BACKGROUNDPLOT" bg))
    (if fd (hnl-lto:putvar "FILEDIA" fd))
    (if cm (hnl-lto:putvar "CMDECHO" cm))
    (if m (hnl-lto:msg m)) (princ))
  (setq bg (getvar "BACKGROUNDPLOT") fd (getvar "FILEDIA") cm (getvar "CMDECHO"))
  (if (and (hnl-lto:putvar "BACKGROUNDPLOT" 0) (hnl-lto:putvar "FILEDIA" 0) (hnl-lto:putvar "CMDECHO" 1))
    (setq result (hnl-lto:try 'command-s (list "_.-PUBLISH" dsd)))
    (setq result "SETVAR_FAILED"))
  (hnl-lto:putvar "BACKGROUNDPLOT" bg) (hnl-lto:putvar "FILEDIA" fd) (hnl-lto:putvar "CMDECHO" cm)
  (setq bg nil fd nil cm nil)
  (hnl-lto:msg (strcat "B\U+1ED9 DSD \U+0111\U+00E3 l\U+01B0u: " dsd))
  (cond ((vl-catch-all-error-p result) (hnl-lto:msg (vl-catch-all-error-message result)))
    ((equal result "SETVAR_FAILED") (hnl-lto:msg "Ch\U+01B0a ch\U+1EA1y Publish do l\U+1ED7i c\U+1EA5u h\U+00ECnh."))
    (split (setq files (vl-directory-files dir "*.pdf" 1))
      (hnl-lto:msg (strcat "T\U+00ECm th\U+1EA5y " (itoa (length files)) "/" (itoa n) " PDF trong " dir ". Ki\U+1EC3m tra log v\U+00E0 n\U+1ED9i dung.")))
    ((and (vl-file-size pdf) (> (vl-file-size pdf) 0))
      (hnl-lto:msg (strcat "\U+0110\U+00E3 t\U+00ECm th\U+1EA5y PDF: " pdf ". Ki\U+1EC3m tra s\U+1ED1 trang v\U+00E0 log.")))
    (T (hnl-lto:msg "Ch\U+01B0a t\U+00ECm th\U+1EA5y PDF. Ki\U+1EC3m tra VIEWPLOTDETAILS ho\U+1EB7c m\U+1EDF DSD b\U+1EB1ng LTO > M\U+1EDF DSD.")))
  (princ))
(defun hnl-lto:output (rows split quality book layers direct / dwg pdf dir dsd lines bad r)
  (cond ((null rows) nil)
    ((not (hnl-lto:save-dwg)) (hnl-lto:msg "\U+0110\U+00E3 d\U+1EEBng; kh\U+00F4ng xu\U+1EA5t b\U+1EA3n v\U+1EBD ch\U+01B0a l\U+01B0u."))
    ((and direct (setq bad (hnl-lto:publishable rows)))
      (hnl-lto:msg "Layout ch\U+01B0a c\U+00F3 m\U+00E1y in ho\U+1EB7c kh\U+1ED5 gi\U+1EA5y h\U+1EE3p l\U+1EC7; ki\U+1EC3m tra Page Setup:")
      (foreach r bad (princ (strcat "\n  " r))))
    ((and direct (not (hnl-lto:confirm-device rows))) (hnl-lto:msg "\U+0110\U+00E3 d\U+1EEBng; ki\U+1EC3m tra Page Setup ho\U+1EB7c l\U+01B0u DSD \U+0111\U+1EC3 duy\U+1EC7t."))
    (T
      (setq dwg (strcat (getvar "DWGPREFIX") (getvar "DWGNAME")))
      (setq pdf (getfiled (if split "HNL Tool - Ch\U+1ECDn t\U+00EAn b\U+1ED9 PDF (t\U+1EA1o th\U+01B0 m\U+1EE5c m\U+1EDBi)" "HNL Tool - Ch\U+1ECDn PDF \U+0111\U+1EA7u ra")
        (strcat (getvar "DWGPREFIX") (vl-filename-base dwg) "_HNL.pdf") "pdf" 1))
      (if pdf
        (progn
          (setq dir (if split (strcat (vl-filename-directory pdf) "\\" (vl-filename-base pdf) "_PDF") (vl-filename-directory pdf))
            dsd (strcat (vl-filename-directory pdf) "\\" (vl-filename-base pdf) ".dsd"))
          (cond
            ((or (hnl-lto:exists dsd) (hnl-lto:exists pdf) (and split (hnl-lto:exists dir)))
              (hnl-lto:msg "\U+0110\U+01B0\U+1EDDng d\U+1EABn PDF/DSD ho\U+1EB7c th\U+01B0 m\U+1EE5c \U+0111\U+00E3 t\U+1ED3n t\U+1EA1i. Ch\U+1ECDn t\U+00EAn m\U+1EDBi, kh\U+00F4ng ghi \U+0111\U+00E8."))
            ((or (vl-some 'hnl-lto:badline (list dwg pdf dir)) (vl-some '(lambda (row) (hnl-lto:badline (cadr row))) rows))
              (hnl-lto:msg "T\U+00EAn ch\U+1EE9a k\U+00FD t\U+1EF1 xu\U+1ED1ng d\U+00F2ng kh\U+00F4ng h\U+1EE3p l\U+1EC7."))
            (T (setq lines (hnl-lto:dsd dwg rows pdf dir split quality book layers))
              (if (and (hnl-lto:write-lines dsd lines) (equal lines (hnl-lto:read-lines dsd)))
                (if (or (not split) (vl-mkdir dir))
                  (if direct (hnl-lto:publish dsd pdf dir split (length rows))
                    (hnl-lto:msg (strcat "\U+0110\U+00E3 l\U+01B0u b\U+1ED9 DSD: " dsd " | d\U+00F9ng LTO > M\U+1EDF DSD \U+0111\U+1EC3 m\U+1EDF l\U+1EA1i.")))
                  (hnl-lto:msg "Kh\U+00F4ng t\U+1EA1o \U+0111\U+01B0\U+1EE3c th\U+01B0 m\U+1EE5c PDF. B\U+1ED9 DSD \U+0111\U+00E3 l\U+01B0u; ki\U+1EC3m tra \U+0111\U+01B0\U+1EDDng d\U+1EABn."))
                (progn (if (findfile dsd) (vl-file-delete dsd))
                  (hnl-lto:msg "Kh\U+00F4ng ghi/\U+0111\U+1ECDc l\U+1EA1i DSD ch\U+00EDnh x\U+00E1c. Th\U+1EED \U+0111\U+01B0\U+1EDDng d\U+1EABn kh\U+00F4ng d\U+1EA5u ho\U+1EB7c d\U+00F9ng Publish g\U+1ED1c.")))))))))
  (princ))
(defun hnl-lto:ui-init (/ q pair)
  (set_tile "dwg" (hnl-lto:short (strcat "DWG: " (getvar "DWGNAME") " | Tab: " (getvar "CTAB")) 100))
  (set_tile "cache" (strcat "LAYOUTREGENCTL: " (hnl-lto:str (hnl-lto:var "LAYOUTREGENCTL"))))
  (set_tile "status" (hnl-lto:short (if hnl-lto:*dashboard-status* hnl-lto:*dashboard-status* "S\U+1EB5n s\U+00E0ng. Kh\U+00F4ng t\U+1EF1 thay \U+0111\U+1ED5i b\U+1EA3n v\U+1EBD khi m\U+1EDF.") 100))
  (start_list "filter") (foreach q '("T\U+1EA5t c\U+1EA3" "Thi\U+1EBFu c\U+1EA5u h\U+00ECnh c\U+01A1 b\U+1EA3n" "M\U+00E1y in kh\U+00E1c PDF") (add_list q)) (end_list)
  (set_tile "search" ui_query) (set_tile "filter" (itoa ui_filter))
  (start_list "quality") (foreach q '("300 / 200 dpi - Nhanh" "600 / 400 dpi - C\U+00E2n b\U+1EB1ng" "1200 / 600 dpi - Chi ti\U+1EBFt") (add_list q)) (end_list)
  (set_tile "quality" (itoa ui_quality)) (set_tile (if ui_split "split" "merge") "1")
  (set_tile "bookmark" (if ui_book "1" "0")) (set_tile "layers" (if ui_layers "1" "0"))
  (set_tile "allow_display" ui_allow)
  (hnl-lto:ui-fill)
  (action_tile "sheets" "(progn (hnl-lto:ui-capture) (hnl-lto:ui-count))")
  (action_tile "search" "(hnl-lto:ui-filter nil)")
  (action_tile "find" "(hnl-lto:ui-filter nil)") (action_tile "clear" "(hnl-lto:ui-filter T)")
  (action_tile "filter" "(hnl-lto:ui-filter nil)")
  (action_tile "all" "(hnl-lto:ui-select 1)") (action_tile "visible" "(hnl-lto:ui-select 2)") (action_tile "none" "(hnl-lto:ui-select 0)")
  (action_tile "up" "(hnl-lto:ui-move -1)") (action_tile "down" "(hnl-lto:ui-move 1)")
  (action_tile "reset" "(hnl-lto:ui-sort 0)") (action_tile "reverse" "(hnl-lto:ui-sort 1)")
  (foreach pair '(("accept" . 1) ("save" . 3) ("goto" . 4) ("model" . 5) ("balance" . 6)
    ("fast" . 7) ("display" . 8) ("test" . 9) ("restore" . 10) ("audit" . 11) ("refresh" . 12) ("load" . 13) ("lowram" . 14) ("native" . 15))
    (action_tile (car pair) (strcat "(hnl-lto:ui-done " (itoa (cdr pair)) ")")))
  (action_tile "cancel" "(done_dialog 0)"))
(defun hnl-lto:cleanup (id tmp)
  (if (and id (> id 0)) (hnl-lto:try 'unload_dialog (list id)))
  (if (and tmp (findfile tmp)) (hnl-lto:try 'vl-file-delete (list tmp))))
(defun c:LTO (/ *error* tmp id rc hnl-lto:*dashboard-active* hnl-lto:*dashboard-status* ui_rows ui_base ui_visible ui_ids ui_vps
    ui_query ui_filter ui_selected ui_split ui_quality ui_book ui_layers ui_allow continue)
  (defun *error* (m)
    (hnl-lto:cleanup id tmp)
    (if m (hnl-lto:msg m)) (princ))
  (setq hnl-lto:*dashboard-active* T ui_base (hnl-lto:rows) ui_rows ui_base ui_ids (hnl-lto:handles ui_rows)
    ui_vps (hnl-lto:vp-counts) ui_query "" ui_filter 0 ui_quality 1 ui_book T ui_allow "0" continue T)
  (while continue
    (setq tmp (vl-filename-mktemp "HNL_LTO_" nil ".dcl") id nil rc 0)
    (if (and (hnl-lto:write-lines tmp (hnl-lto:dcl-lines)) (setq id (load_dialog tmp)) (> id 0)
        (new_dialog "hnl_lto_main" id))
      (progn (hnl-lto:ui-init) (setq rc (start_dialog)))
      (hnl-lto:msg "Kh\U+00F4ng t\U+1EA3i/m\U+1EDF \U+0111\U+01B0\U+1EE3c DCL."))
    (hnl-lto:cleanup id tmp) (setq id nil tmp nil)
      ;; All CAD operations run AFTER start_dialog returns, never in tile callbacks.
      (cond ((member rc '(1 3)) (hnl-lto:output ui_selected ui_split ui_quality ui_book ui_layers (= rc 1)))
        ((= rc 4) (if (hnl-lto:putvar "CTAB" (cadr (car ui_selected))) (setq continue nil)))
        ((= rc 5) (if (hnl-lto:putvar "TILEMODE" 1) (setq continue nil)))
        ((= rc 6) (hnl-lto:fast 1)) ((= rc 7) (hnl-lto:fast 2))
        ((= rc 14) (hnl-lto:fast 0))
        ((= rc 8) (hnl-lto:display-off) (setq ui_allow "0"))
        ((= rc 9) (hnl-lto:benchmark T))
        ((= rc 10) (hnl-lto:restore-profile) (hnl-lto:restore-display) (hnl-lto:msg "\U+0110\U+00E3 x\U+1EED l\U+00FD kh\U+00F4i ph\U+1EE5c; xem F2 n\U+1EBFu c\U+00F3 c\U+1EA3nh b\U+00E1o."))
        ((= rc 11) (hnl-lto:audit))
        ((= rc 12) (hnl-lto:msg "\U+0110\U+00E3 l\U+00E0m m\U+1EDBi danh s\U+00E1ch Layout."))
        ((member rc '(13 15)) (setq continue nil))
        (T (setq continue nil)))
      (if continue
        (progn (setq ui_base (hnl-lto:rows) ui_rows (hnl-lto:refresh-order ui_rows ui_base)
          ui_ids (hnl-lto:keep-handles ui_ids ui_rows) ui_vps (hnl-lto:vp-counts)))))
  (hnl-lto:cleanup id tmp) (setq id nil tmp nil)
  (cond ((equal rc 13) (hnl-lto:msg "Ch\U+1ECDn DSD \U+0111\U+00E3 l\U+01B0u; duy\U+1EC7t l\U+1EA1i c\U+1EA5u h\U+00ECnh v\U+00E0 \U+0111\U+01B0\U+1EDDng d\U+1EABn trong Publish.")
      (initdia) (command "_.+PUBLISH"))
    ((equal rc 15) (hnl-lto:msg "Publish g\U+1ED1c: th\U+00EAm DWG kh\U+00E1c ho\U+1EB7c m\U+1EDF DSD; danh s\U+00E1ch HNL kh\U+00F4ng t\U+1EF1 chuy\U+1EC3n sang.")
      (initdia) (command "_.PUBLISH")))
  (princ))
;; Compatibility aliases: one dashboard, no independent menus.
(defun c:LTOA () (c:LTO))
(defun c:LTOT () (c:LTO))
(defun c:LTOPDF () (c:LTO))
(defun c:LTOLOAD () (c:LTO))
(hnl-lto:msg "Layout & PDF Manager v1.1.0 TEST | L\U+1EC7nh: LTO")
(princ)
