;;; Oracle emitter used by scripts/oracle/generate.sh.
;;; Loads a fixture, runs find-plans with the options plist, prints the oracle format
;;; (docs: .superpowers shared-formats; C# twin: PlanFormatter.FormatOracle).
;;;
;;; Reads ORACLE_FIXTURE (.lisp file) and ORACLE_OPTIONS (.options file) from the environment.
;;; Output (stdout):
;;;   PLANS n / PLAN i COST c.cc / "%3d: step: cost" lines / [TREE ...] / END
;;; TREE lines are normalized (C# twin: PlanFormatter.NormalizeGenerated): every uninterned symbol -- the gensym'd
;;; method/branch labels and standardized variables, whose counters cannot match the port's -- is replaced by
;;; #:<prefix>/G1, #:<prefix>/G2, ... where <prefix> is the symbol name up to its first digit (METH-DELIVER4840--485
;;; -> #:METH-DELIVER/G1, ?Z123 -> #:?Z/G2) and the number counts distinct symbols in order of first appearance
;;; (depth first, car before cdr). Interned symbols are untouched.

(defpackage :shop-oracle-emit
  (:use :common-lisp))
(in-package :shop-oracle-emit)

(defun fail (fmt &rest args)
  (format *error-output* "~&emit: ~?~%" fmt args)
  (uiop:quit 1))

(defun read-options (path)
  (with-open-file (in path)
    (let ((*package* (find-package :shop-user)))
      (read in))))

(defun normalize-generated (tree)
  (let ((names (make-hash-table :test 'eq))
        (n 0))
    (labels ((walk (x)
               (cond ((consp x)
                      (let ((a (walk (car x))))
                        (cons a (walk (cdr x)))))
                     ((and x (symbolp x) (null (symbol-package x)))
                      (or (gethash x names)
                          (let ((name (symbol-name x)))
                            (setf (gethash x names)
                                  (format nil "#:~a/G~d"
                                          (subseq name 0 (or (position-if #'digit-char-p name) (length name)))
                                          (incf n))))))
                     (t x))))
      (walk tree))))

(defun strip-key (plist key)
  (loop for (k v) on plist by #'cddr
        unless (eq k key) append (list k v)))

(defun main ()
  (let* ((fixture (or (uiop:getenv "ORACLE_FIXTURE") (fail "ORACLE_FIXTURE not set")))
         (options (read-options (or (uiop:getenv "ORACLE_OPTIONS") (fail "ORACLE_OPTIONS not set"))))
         (problem-name (getf options :problem))
         (shop::*define-silently* t))
    (handler-bind ((error (lambda (c) (fail "~a" c))))
      ;; Loading may print (e.g. singleton-variable warnings on *standard-output*): keep it out of the oracle text.
      (let ((*package* (find-package :shop-user))
            (*standard-output* (make-broadcast-stream)))
        (load fixture))
      (let* ((problem (if problem-name
                          (shop::find-problem problem-name)
                          shop::*problem*))
             (find-args (append (strip-key (strip-key options :problem) :verbose)
                                (list :verbose 0))))
        (unless problem (fail "no problem defined"))
        (multiple-value-bind (plans time trees)
            ;; Domains may print while planning (e.g. a precondition calling PPRINT): keep it out too.
            (let ((*standard-output* (make-broadcast-stream)))
              (apply #'shop:find-plans problem find-args))
          (declare (ignore time))
          (let ((*print-length* nil)
                (*print-pretty* nil)
                (*print-right-margin* 10000)
                (*package* (symbol-package (shop::problem-name problem))))
            (format t "PLANS ~d~%" (length plans))
            (loop for plan in plans
                  for n from 1
                  do (format t "PLAN ~d COST ~,2f~%" n (shop::plan-cost plan))
                     (loop with i = 0
                           for (step cost) on plan by #'cddr
                           ;; Only SHOP3's own no-op (SHOP::!!INOP, which strip-NOPs already removes); a
                           ;; domain's own SHOP-USER::!!INOP is an ordinary internal operator and is kept.
                           unless (and (consp step) (eq (car step) 'shop::!!inop))
                             do (format t "~3d: ~a: ~,2f~%" (incf i) step cost))
                     (when (and (getf options :plan-tree) trees)
                       (format t "TREE ~a~%" (normalize-generated (nth (1- n) trees)))))
            (format t "END~%")))))))

(main)
(uiop:quit 0)
