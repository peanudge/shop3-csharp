;;; Command-line planner used by scripts/lisp/plan.sh.
;;; Mirrors shop3/buildapp/shop-app-entrypoints.lisp (the upstream `shop` / `ess-shop`
;;; CLI) without its clingon/buildapp dependencies: same planners, same plan output format.
;;;
;;; Reads its arguments from the PLAN_ARGS environment variable (one per line), set by plan.sh.

(defpackage :shop-plan-cli
  (:use :common-lisp))
(in-package :shop-plan-cli)

(defun separator ()
  (format t "~&======================================================================~%"))

(defun print-plan (plan)
  ;; Same format as upstream PRINT-PLAN: "  n: (STEP ARGS...): cost"
  (let ((*print-length* nil)
        (*print-right-margin* 10000)
        (*package* (symbol-package (shop::problem-name shop::*problem*))))
    (separator)
    (loop for (step cost) on plan by #'cddr
          for i from 1
          do (format t "~3d:~t~a:~t~,2f~%" i step cost))
    (separator)))

(defun print-tree (sexp)
  (let ((*print-length* nil)
        (*package* (symbol-package (shop::problem-name shop::*problem*))))
    (pprint sexp)
    (terpri)))

(defun fail (fmt &rest args)
  (format *error-output* "~&plan: ~?~%" fmt args)
  (uiop:quit 1))

(defun main ()
  (let* ((args (remove "" (uiop:split-string (or (uiop:getenv "PLAN_ARGS") "")
                                             :separator '(#\Newline))
                       :test #'string=))
         (ess (member "--ess" args :test #'string=))
         (tree (member "--tree" args :test #'string=))
         (files (remove-if (lambda (a) (uiop:string-prefix-p "--" a)) args))
         (shop::*define-silently* t))
    (unless files
      (fail "no input files"))
    (handler-bind ((error (lambda (c) (fail "~a" c))))
      (let ((*package* (find-package :shop-user)))
        (dolist (f files)
          (load f :if-does-not-exist t)))
      (unless shop::*problem*
        (fail "no problem defined (use defproblem)"))
      (if ess
          ;; Explicit Stack Search, like upstream `ess-shop`
          (let ((retvals (shop:find-plans-stack shop::*problem* :plan-tree tree
                                                                :unpack-returns nil)))
            (unless retvals (fail "no plan for ~a" (shop::problem-name shop::*problem*)))
            (print-plan (shop:plan (first retvals)))
            (when tree
              (print-tree (plan-tree:plan-tree->sexp (shop:tree (first retvals))))))
          ;; Classic search, like upstream `shop`
          (multiple-value-bind (plans time trees)
              (shop:find-plans shop::*problem* :plan-tree tree :verbose 0)
            (declare (ignore time))
            (unless plans (fail "no plan for ~a" (shop::problem-name shop::*problem*)))
            (print-plan (first plans))
            (when tree
              (print-tree (first trees))))))))

(main)
(uiop:quit 0)
