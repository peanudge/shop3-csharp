(in-package :shop-user)
;;; Planning-level counterpart of shop3/examples/protection-test.lisp. That file is a FiveAM test that calls
;;; APPLY-OPERATOR directly; here its six operators are driven through FIND-PLANS instead, one problem per
;;; scenario of its header comment (numbers below), plus backtracking over protection violations.
;;; Protections: shop3/planning-engine/protections.lisp, task-reductions.lisp:165-200.

(defdomain protection-test-domain
    (
     (:operator (!positive-op)
                ()                      ;no preconditions
                ()
                ((prop)))
     (:operator (!negative-op)
                ()                      ;no preconditions
                ((prop))
                ())
     (:operator (!add-protect)
                ()
                ()
                ((:protection (prop))))
     (:operator (!remove-protect)
                ()
                ((:protection (prop)))
                ())
     (:operator (!add-neg-protect)
                ()
                ()
                ((:protection (not (prop)))))
     (:operator (!remove-neg-protect)
                ()
                ((:protection (not (prop))))
                ())
     ;; Deletes and re-adds the protected atom: protections are checked after the adds, so this is allowed.
     (:operator (!refresh)
                ((prop))
                ((prop))
                ((prop)))
     (:operator (!protect-at ?x)
                ((at ?x))
                ()
                ((:protection (at ?x))))
     (:operator (!unprotect-at ?x)
                ()
                ((:protection (at ?x)))
                ())
     (:operator (!leave ?x)
                ((at ?x))
                ((at ?x))
                ((left ?x)))

     ;; Two methods: the first violates the protection, so the planner must backtrack into the second.
     (:method (toggle)
              ()
              ((!negative-op)))
     (:method (toggle)
              ()
              ((!refresh)))

     ;; Protects (at ?x) for each ?x the precondition yields, then leaves B: B comes first (newest atom) and
     ;; violates the protection, so only ?x = A survives.
     (:method (guard-and-leave)
              ((at ?x))
              (:ordered (!protect-at ?x) (!leave b) (!unprotect-at ?x)))))

;;; 4. remove a protection, then the deleting action is fine again
(defproblem p-add-remove protection-test-domain
  ()
  ((!positive-op) (!add-protect) (!remove-protect) (!negative-op)))

;;; 3. the deleting action cannot follow the protection
(defproblem p-violation protection-test-domain
  ()
  ((!positive-op) (!add-protect) (!negative-op)))

;;; 3. negated protection: the adding action cannot follow it
(defproblem p-neg-violation protection-test-domain
  ()
  ((!add-neg-protect) (!positive-op)))

;;; 4./5. negated protection added and removed
(defproblem p-neg-add-remove protection-test-domain
  ()
  ((!add-neg-protect) (!remove-neg-protect) (!positive-op)))

;;; 6. protection arithmetic: added twice, removed once -> still protected
(defproblem p-count-twice-once protection-test-domain
  ()
  ((!positive-op) (!add-protect) (!add-protect) (!remove-protect) (!negative-op)))

;;; 6. added twice, removed twice -> unprotected
(defproblem p-count-twice-twice protection-test-domain
  ()
  ((!positive-op) (!add-protect) (!add-protect) (!remove-protect) (!remove-protect) (!negative-op)))

;;; 6. negated, added twice, removed once / twice
(defproblem p-neg-count-twice-once protection-test-domain
  ()
  ((!add-neg-protect) (!add-neg-protect) (!remove-neg-protect) (!positive-op)))

(defproblem p-neg-count-twice-twice protection-test-domain
  ()
  ((!add-neg-protect) (!add-neg-protect) (!remove-neg-protect) (!remove-neg-protect) (!positive-op)))

;;; removing a protection that was never added: the count stays at 0
(defproblem p-remove-unprotected protection-test-domain
  ((prop))
  ((!remove-protect) (!negative-op)))

;;; delete and re-add of a protected atom in one operator
(defproblem p-refresh protection-test-domain
  ()
  ((!positive-op) (!add-protect) (!refresh) (!remove-protect)))

;;; backtracking over methods: the violating reduction is abandoned
(defproblem p-backtrack-method protection-test-domain
  ()
  ((!positive-op) (!add-protect) (toggle) (!remove-protect)))

;;; backtracking over task order: negative-op first violates, so the state change is retracted
(defproblem p-backtrack-unordered protection-test-domain
  ((prop))
  (:ordered (!add-protect) (:unordered (!negative-op) (!remove-protect))))

;;; protections carry the operator's bindings; backtracking over method bindings
(defproblem p-backtrack-bindings protection-test-domain
  ((at a) (at b))
  ((guard-and-leave)))
