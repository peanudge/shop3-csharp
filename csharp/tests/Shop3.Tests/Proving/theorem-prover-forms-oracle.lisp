;;; Oracle for tests/Shop3.Tests/Proving/TheoremProverFormsTests.cs. Run: scripts/lisp/run.sh <this file>
(defun mk (atoms) (shop.common::make-initial-state nil :mixed atoms))
(defmacro q (label domain atoms goal &rest keys)
  `(progn
     (setf *domain* (find-domain ',domain))
     (format t "~&~a: ~s~%" ,label
             (handler-case
                 (mapcar (lambda (bl) (mapcar (lambda (b) (cons (shop.unifier:binding-var b) (shop.unifier:binding-val b))) bl))
                         (shop3.theorem-prover:find-satisfiers ',goal (mk ',atoms) :domain *domain* ,@keys))
               (error (e) (list :error (type-of e) (princ-to-string e)))))))

(defdomain (tpf-empty :redefine-ok t) ())

;; FORALL / SHOP-FORALL
(q "forall-ok" tpf-empty ((p a) (p b) (q a) (q b)) (forall (?x) ((p ?x)) ((q ?x))))
(q "forall-fail" tpf-empty ((p a) (p b) (q a)) (forall (?x) ((p ?x)) ((q ?x))))
(q "forall-vacuous" tpf-empty ((q a)) (forall (?x) ((p ?x)) ((q ?x))))
(q "forall-then" tpf-empty ((p a) (q a) (r 1) (r 2)) ((forall (?x) ((p ?x)) ((q ?x))) (r ?y)))
;; SHOP-FORALL is exported from SHOP3.THEOREM-PROVER but not imported into SHOP-USER: unqualified, it is an
;; ordinary predicate here. The C# port follows that: SHOP-FORALL is an ordinary predicate.
(q "shop-forall-unqualified" tpf-empty ((p a) (p b) (q a) (q b)) (shop-forall (?x) ((p ?x)) ((q ?x))))
(q "shop-forall" tpf-empty ((p a) (p b) (q a) (q b)) (shop3.theorem-prover:shop-forall (?x) ((p ?x)) ((q ?x))))
(q "shop-forall-fail" tpf-empty ((p a) (p b) (q a)) (shop3.theorem-prover:shop-forall (?x) ((p ?x)) ((q ?x))))
;; EXISTS
(q "exists-ok" tpf-empty ((p a) (p b) (q b)) (exists (?x) ((p ?x)) ((q ?x))))
(q "exists-fail" tpf-empty ((p a) (p b) (q c)) (exists (?x) ((p ?x)) ((q ?x))))
(q "exists-then" tpf-empty ((p a) (p b) (q b) (r 1) (r 2)) ((exists (?x) ((p ?x)) ((q ?x))) (r ?y)))
;; SETOF / BAGOF
(q "setof" tpf-empty ((p a 1) (p b 1) (p c 2)) (setof ?n (p ?x ?n) ?l))
(q "bagof" tpf-empty ((p a 1) (p b 1) (p c 2)) (bagof ?n (p ?x ?n) ?l))
(q "setof-empty" tpf-empty ((r 1)) (setof ?n (p ?x ?n) ?l))
(q "bagof-empty" tpf-empty ((r 1)) (bagof ?n (p ?x ?n) ?l))
(q "setof-then" tpf-empty ((p a) (p b) (s (a b)) (s (b a))) ((setof ?x (p ?x) ?l) (s ?l)))
;; ASSIGN
(q "assign-unbound" tpf-empty ((p a)) (assign ?y (+ 1 2)))
(q "assign-quoted" tpf-empty ((p a)) (assign ?y 'foo))
(q "assign-bound" tpf-empty ((p 3) (p 4) (p 3.0)) ((p ?x) (assign ?x (+ 1 2))))
(q "assign-equalp" tpf-empty ((p 3.0) (p 4)) ((p ?x) (assign ?x (+ 1 2))))
(q "assign-const-match" tpf-empty ((p a)) (assign 3 (+ 1 2)))
(q "assign-const-mismatch" tpf-empty ((p a)) (assign 4 (+ 1 2)))
(q "assign-then" tpf-empty ((p 1) (p 2)) ((p ?x) (assign ?y (* ?x 10))))
;; ASSIGN*
(q "assign*-unbound" tpf-empty ((p a)) (assign* ?y (list 1 2 3)))
(q "assign*-bound" tpf-empty ((p 2) (p 5)) ((p ?x) (assign* ?x (list 1 2 3))))
(q "assign*-then" tpf-empty ((r 2) (r 3)) ((assign* ?y (list 1 2 3)) (r ?y)))
(q "assign*-dupes" tpf-empty ((p a)) (assign* ?y (list 1 2 1)))
;; CALL / EVAL
(q "call-true" tpf-empty ((p a)) (call > 3 2))
(q "call-false" tpf-empty ((p a)) (call > 2 3))
(q "call-filter" tpf-empty ((p 1) (p 2) (p 3) (p 4)) ((p ?x) (call > ?x 2)))
(q "eval-true" tpf-empty ((p a)) (eval (> 3 2)))
(q "eval-false" tpf-empty ((p a)) (eval (> 2 3)))
(q "eval-filter" tpf-empty ((p 1) (p 2) (p 3) (p 4)) ((p ?x) (eval (> ?x 2))))
;; :SORT-BY
(q "sort-by-none" tpf-empty ((dist a 3) (dist b 1) (dist c 2) (dist d 1)) (dist ?x ?d))
(q "sort-by-asc" tpf-empty ((dist a 3) (dist b 1) (dist c 2) (dist d 1)) (:sort-by ?d (dist ?x ?d)))
(q "sort-by-desc" tpf-empty ((dist a 3) (dist b 1) (dist c 2) (dist d 1)) (:sort-by ?d #'> (dist ?x ?d)))
(q "sort-by-expr" tpf-empty ((dist a -3) (dist b 1) (dist c 2) (dist d -1)) (:sort-by (* ?d ?d) #'> ((dist ?x ?d))))
(q "sort-by-single" tpf-empty ((dist a 3)) (:sort-by (car ?d) (dist ?x ?d)))
(q "sort-by-empty" tpf-empty ((p a)) (:sort-by ?d (dist ?x ?d)))
;; :FIRST
(q "first" tpf-empty ((p a) (p b) (p c)) (:first (p ?x)))
(q "first-conj" tpf-empty ((p a) (p b) (p c) (q a) (q b)) (:first (p ?x) (q ?x)))
(q "first-none" tpf-empty ((p a)) (:first (q ?x)))
;; :RANDOM
(q "random" tpf-empty ((p a) (p b) (p c)) (:random (p ?x)))
(q "random-empty" tpf-empty ((p a)) (:random (q ?x)))
;; ENFORCE
(q "enforce-ok" tpf-empty ((p a) (p b)) (enforce (p ?x) "no p"))
(q "enforce-fail" tpf-empty ((p a)) (enforce (q ?x) "no q for ~a and ~s" foo "bar"))
(q "enforce-subst" tpf-empty ((r b)) ((r ?y) (enforce (q ?y) "no q for ~a" ?y)))
;; :EXTERNAL (no *external-access*: falls back to find-satisfiers on the arguments)
(q "external" tpf-empty ((p a) (p b)) (:external (p ?x)))
(q "external-conj" tpf-empty ((p a) (p b) (q b)) ((:external (p ?x)) (q ?x)))
