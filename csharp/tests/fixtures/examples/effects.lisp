(in-package :shop-user)
;;; Effect forms of APPLY-OPERATOR (shop3/planning-engine/task-reductions.lisp:214-245): FORALL in delete and add
;;; lists, the FAIL token (skipped), a variable-valued add list, and internal (!!) operators, which stay in the plan.

(defdomain effects
    (
     ;; delete every (on ?b ?x), add (clear ?b) for each
     (:operator (!clear-all ?x)
                ()
                ((forall (?b) ((on ?b ?x)) ((on ?b ?x))))
                ((forall (?b) ((on ?b ?x)) ((clear ?b) (was-on ?b ?x)))))
     ;; FAIL entries in effect lists are skipped
     (:operator (!with-fail ?x)
                ()
                (fail (old ?x))
                (fail (new ?x) fail))
     ;; the whole add list is the value of ?g
     (:operator (!!assert ?g)
                ()
                ()
                ?g)
     (:operator (!!retract ?g)
                ()
                ?g
                ())
     (:operator (!check ?x)
                ((clear ?x))
                ()
                ((checked ?x)))
     (:operator (!report ?x ?y)
                ((was-on ?x ?y))
                ()
                ())
     (:operator (!need-new ?x)
                ((new ?x) (not (old ?x)))
                ()
                ())

     (:method (sweep ?x)
              ((on ?b ?x))
              (:ordered (!clear-all ?x) (!check ?b) (!report ?b ?x)))
     (:method (assert-then-check ?atoms ?x)
              ()
              (:ordered (!!assert ?atoms) (!check ?x)))
     (:method (assert-retract ?atoms ?x)
              ()
              (:ordered (!!assert ?atoms) (!!retract ?atoms) (!check ?x)))))

(defproblem p-forall effects
  ((on a t) (on b t) (on c d))
  ((sweep t) (!check a) (!check b)))

(defproblem p-forall-none effects
  ((on c d))
  ((!clear-all t)))

(defproblem p-fail-token effects
  ((old k))
  ((!with-fail k) (!need-new k)))

(defproblem p-assert effects
  ()
  ((assert-then-check ((clear z) (other z)) z)))

;;; the retract undoes the assert, so !check fails: no plan
(defproblem p-assert-retract effects
  ()
  ((assert-retract ((clear z)) z)))
